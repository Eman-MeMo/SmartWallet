using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

/// <summary>
/// A SQL Server trigger that makes one specific write fail, plus the checks that prove it was installed,
/// that it fired exactly once, and what the database looked like at the moment it fired.
/// The trigger's error message carries a snapshot of the database taken inside the failing transaction.
/// Requires a TestApp created with allowDatabaseTriggers: true.
/// </summary>
public sealed class FailureTrigger
{
    private readonly TestApp _app;
    private readonly string _table;
    private readonly bool _insteadOf;
    private readonly string _createSql;

    public string Name { get; }
    public string Point { get; }

    private FailureTrigger(TestApp app, string point, string table, bool insteadOf, string operation, string condition)
    {
        _app = app;
        _table = table;
        _insteadOf = insteadOf;
        Point = point;
        Name = "fail_at_" + point.Replace('-', '_');

        // No curly braces anywhere in this text: ExecuteSqlRaw treats them as format placeholders.
        _createSql =
            "CREATE TRIGGER [" + Name + "] ON [" + table + "] " + (insteadOf ? "INSTEAD OF " : "AFTER ") + operation + " AS " +
            "BEGIN IF " + condition + " BEGIN " +
            "DECLARE @message nvarchar(2048) = " + Snapshot(point) + "; " +
            "THROW 50000, @message, 1; " +
            "END END";
    }

    // ---- the failure points used by the tests --------------------------------------------------------

    /// <summary>Every LedgerEntry insert fails (the row is never written). Used by deposit and withdraw.</summary>
    public static FailureTrigger LedgerInsert(TestApp app)
        => new(app, "ledger-insert", "LedgerEntry", true, "INSERT", "1 = 1");

    /// <summary>The recipient's (Credit) ledger entry fails after it was inserted.</summary>
    public static FailureTrigger CreditLedgerInsert(TestApp app)
        => new(app, "credit-ledger-insert", "LedgerEntry", false, "INSERT", "EXISTS (SELECT 1 FROM inserted WHERE Direction = 1)");

    /// <summary>The sender's (Debit) ledger entry fails after it was inserted.</summary>
    public static FailureTrigger DebitLedgerInsert(TestApp app)
        => new(app, "debit-ledger-insert", "LedgerEntry", false, "INSERT", "EXISTS (SELECT 1 FROM inserted WHERE Direction = 0)");

    /// <summary>A wallet update that INCREASES a balance fails (the credit side of a transfer).</summary>
    public static FailureTrigger CreditWalletUpdate(TestApp app)
        => new(app, "credit-wallet-update", "Wallet", false, "UPDATE",
               "EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.Id = i.Id WHERE i.AvailableBalance > d.AvailableBalance)");

    /// <summary>The Transaction insert fails (the row is never written).</summary>
    public static FailureTrigger TransactionInsert(TestApp app)
        => new(app, "transaction-insert", "Transaction", true, "INSERT", "1 = 1");

    /// <summary>The wallet insert fails (the row is never written). Used by registration.</summary>
    public static FailureTrigger WalletInsert(TestApp app)
        => new(app, "wallet-insert", "Wallet", true, "INSERT", "1 = 1");

    public static FailureTrigger ForTransferPoint(TestApp app, string failurePoint) => failurePoint switch
    {
        "credit-wallet-update" => CreditWalletUpdate(app),
        "debit-ledger-entry-insert" => DebitLedgerInsert(app),
        "transaction-insert" => TransactionInsert(app),
        _ => throw new ArgumentOutOfRangeException(nameof(failurePoint))
    };

    // ---- install / verify / drop ----------------------------------------------------------------------

    /// <summary>Creates the trigger and checks it exists, is enabled, and sits on the intended table with the intended timing.</summary>
    public async Task InstallAsync()
    {
        await using var db = _app.Db.CreateContext();
        await db.Database.ExecuteSqlRawAsync(_createSql);

        var installed = await CountAsync(db, "name = N'" + Name + "' AND is_disabled = 0" +
            " AND is_instead_of_trigger = " + (_insteadOf ? 1 : 0) +
            " AND parent_id = OBJECT_ID(N'[dbo].[" + _table + "]')");
        Assert.True(installed == 1,
            $"Trigger [{Name}] was not created as an enabled {(_insteadOf ? "INSTEAD OF" : "AFTER")} trigger on [{_table}].");
    }

    /// <summary>
    /// Proves the trigger fired: the server logged a SqlException (error 50000) raised BY this trigger, carrying this
    /// failure point, exactly once (counted as distinct exception instances, because one failure is logged by several
    /// components), while saving changes, inside an open transaction. Returns what the database looked like when it fired.
    /// </summary>
    public Firing AssertFiredExactlyOnce()
    {
        var hits = _app.Logs.Entries
            .Select(entry => (Entry: entry, Sql: Chain(entry.Exception).OfType<SqlException>().FirstOrDefault()))
            .Where(x => x.Sql is { Number: 50000 } &&
                        x.Sql.Message.StartsWith("fail_injection|point=" + Point + "|", StringComparison.Ordinal))
            .ToList();

        Assert.True(hits.Count > 0,
            $"The server logged no error raised by trigger [{Name}]: the trigger did not fire during this test, " +
            "so the failure (if any) did not happen at the intended point.");

        var distinctErrors = hits.Select(h => (object)h.Sql!).Distinct(ReferenceEqualityComparer.Instance).ToList();
        Assert.True(distinctErrors.Count == 1, $"Trigger [{Name}] fired {distinctErrors.Count} times; expected exactly once.");

        var sql = hits[0].Sql!;
        Assert.Contains(Name, sql.Procedure);   // the error was raised by the trigger itself

        // The failure happened while writing (SaveChanges), not while reading.
        Assert.Contains(hits, h => Chain(h.Entry.Exception).Any(e => e is DbUpdateException));

        var firing = new Firing(sql.Message);

        // A trigger always runs inside the transaction of the statement that fired it.
        Assert.True(firing.Count("trancount") >= 1, "The trigger ran outside any transaction. " + firing.Message);

        return firing;
    }

    /// <summary>Drops the trigger and checks it is really gone.</summary>
    public async Task DropAsync()
    {
        await using var db = _app.Db.CreateContext();
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER [dbo].[" + Name + "]");

        Assert.Equal(0, await CountAsync(db, "name = N'" + Name + "'"));
    }

    // ---- internals ------------------------------------------------------------------------------------

    private static async Task<int> CountAsync(SmartWalletContext db, string where)
        => await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.triggers WHERE " + where).SingleAsync();

    private static IEnumerable<Exception> Chain(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            yield return current;
    }

    /// <summary>
    /// Evaluated INSIDE the failing transaction, so it shows what had already been written at that moment.
    /// Numeric fields are plain counts; walletBalances is a list of id:balance pairs and is EMPTY when there are no wallets.
    /// </summary>
    private static string Snapshot(string point)
        => "CONCAT('fail_injection|point=" + point + "'," +
           " '|trancount=', @@TRANCOUNT," +
           " '|users=', (SELECT COUNT(*) FROM [AspNetUsers])," +
           " '|userRoles=', (SELECT COUNT(*) FROM [AspNetUserRoles])," +
           " '|transactions=', (SELECT COUNT(*) FROM [Transaction])," +
           " '|ledgerEntries=', (SELECT COUNT(*) FROM [LedgerEntry])," +
           " '|walletCount=', (SELECT COUNT(*) FROM [Wallet])," +
           " '|walletBalances=', COALESCE((SELECT STRING_AGG(CONCAT(Id, ':', AvailableBalance), ',') WITHIN GROUP (ORDER BY Id) FROM [Wallet]), ''))";

    /// <summary>The database as it was, inside the transaction, at the instant the trigger fired.</summary>
    public sealed class Firing
    {
        public Firing(string message)
        {
            // SqlClient joins every error of a batch into Message, separated by line breaks. Ours is always the first line.
            Message = message.Split('\n')[0].TrimEnd('\r');

            Fields = Message.Split('|').Skip(1)
                .Select(part => (Index: part.IndexOf('='), Part: part))
                .Where(x => x.Index > 0)
                .ToDictionary(x => x.Part[..x.Index], x => x.Part[(x.Index + 1)..]);
        }

        public string Message { get; }
        public IReadOnlyDictionary<string, string> Fields { get; }

        /// <summary>A numeric snapshot field (users, transactions, walletCount...). Explains itself if it is missing or not a number.</summary>
        public int Count(string field)
        {
            if (!Fields.TryGetValue(field, out var raw))
                throw new InvalidOperationException(
                    $"The snapshot has no field '{field}'. Fields: {string.Join(", ", Fields.Keys)}. Message: {Message}");

            if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                throw new InvalidOperationException(
                    $"Snapshot field '{field}' is not a count (value: '{raw}'). Message: {Message}");

            return value;
        }

        /// <summary>Wallet id to balance, as they were inside the failing transaction. Empty when no wallet existed yet.</summary>
        public IReadOnlyDictionary<int, decimal> WalletBalances
        {
            get
            {
                var raw = Fields.GetValueOrDefault("walletBalances", "");
                var result = new Dictionary<int, decimal>();
                foreach (var pair in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = pair.Split(':');
                    if (parts.Length != 2 ||
                        !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                        !decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var balance))
                        throw new InvalidOperationException($"Snapshot field 'walletBalances' is malformed ('{raw}'). Message: {Message}");

                    result[id] = balance;
                }
                return result;
            }
        }

        public override string ToString() => Message;
    }
}