using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class ConcurrencyInvariantTests
{
    private const string DepositUrl = "/api/wallet/deposit";
    private const string WithdrawUrl = "/api/wallet/withdraw";
    private const string TransferUrl = "/api/wallet/transfer";
    private const string Alice = "a@example.com";
    private const string Bob = "b@example.com";
    private const string Carol = "c@example.com";

    private sealed class Env : IAsyncDisposable
    {
        public required TestApp App { get; init; }
        public required Dictionary<string, HttpClient> Clients { get; init; }
        public HttpClient this[string email] => Clients[email];

        public async ValueTask DisposeAsync()
        {
            foreach (var client in Clients.Values) client.Dispose();
            await App.DisposeAsync();
        }
    }

    /// <summary>Logged-in users, each with the given starting balance (set directly, so it has no ledger entry).</summary>
    private static async Task<Env> StartAsync(params (string Email, string Phone, decimal Balance)[] users)
    {
        var app = await TestApp.CreateAsync();
        var clients = new Dictionary<string, HttpClient>();
        foreach (var (email, phone, balance) in users)
        {
            clients[email] = await AuthTestHelper.CreateLoggedInClientAsync(app, email, phone);
            await SetBalanceAsync(app, email, balance);
        }
        return new Env { App = app, Clients = clients };
    }

    private sealed record Op(string From, string Kind, string? To, decimal Amount, string Key);

    private static Task<HttpResponseMessage> SendAsync(Env env, Op op) => op.Kind switch
    {
        "deposit" => PostAsync(env[op.From], DepositUrl, Body(op.Amount), op.Key),
        "withdraw" => PostAsync(env[op.From], WithdrawUrl, Body(op.Amount), op.Key),
        _ => PostAsync(env[op.From], TransferUrl,
            JsonSerializer.Serialize(new { recipientEmail = op.To, amount = op.Amount }), op.Key)
    };

    /// <summary>Replays a wallet's entries in order: every BalanceAfter must match and the end must equal the balance.</summary>
    private static void AssertLedgerReplays(IEnumerable<LedgerEntry> entriesInOrder, decimal start, decimal expectedFinal)
    {
        var running = start;
        foreach (var entry in entriesInOrder)
        {
            running += entry.Direction == LedgerEntryDirection.Credit ? entry.Amount : -entry.Amount;
            Assert.Equal(running, entry.BalanceAfter);
            Assert.True(entry.BalanceAfter >= 0m, "A balance went negative.");
        }
        Assert.Equal(expectedFinal, running);
    }

    // ------------------------------------------------------------ mixed workload

    [Fact]
    public async Task Mixed_parallel_workload_keeps_every_money_invariant()
    {
        await using var env = await StartAsync(
            (Alice, "01234567890", 1000m), (Bob, "01234567891", 1000m), (Carol, "01234567892", 1000m));

        // Amounts are small compared with the balances, so every operation must succeed.
        var ops = new List<Op>();
        void Add(int count, string from, string kind, string? to, decimal amount)
        {
            for (var i = 0; i < count; i++)
                ops.Add(new Op(from, kind, to, amount, $"mix-{ops.Count}"));
        }
        Add(5, Alice, "deposit", null, 50m);
        Add(5, Bob, "deposit", null, 30m);
        Add(5, Carol, "deposit", null, 20m);
        Add(5, Alice, "withdraw", null, 40m);
        Add(5, Bob, "withdraw", null, 25m);
        Add(5, Carol, "withdraw", null, 10m);
        Add(6, Alice, "transfer", Bob, 15m);   // ring: A to B, B to C, C to A ...
        Add(6, Bob, "transfer", Carol, 12m);
        Add(6, Carol, "transfer", Alice, 9m);
        Add(4, Bob, "transfer", Alice, 5m);    // ... plus one opposite direction

        var rng = new Random(20261130);
        var shuffled = ops.OrderBy(_ => rng.Next()).ToList(); // fixed seed: same order on every run

        var responses = await Task.WhenAll(shuffled.Select(op => SendAsync(env, op)).ToList());

        var unexpected = shuffled.Zip(responses)
            .Where(pair => pair.Second.StatusCode != HttpStatusCode.Created)
            .Select(pair => $"{pair.First.Kind} {pair.First.From}->{pair.First.To} {pair.First.Amount}: {(int)pair.Second.StatusCode}")
            .ToList();
        Assert.True(unexpected.Count == 0, "Unexpected responses: " + string.Join("; ", unexpected));

        await using var db = env.App.Db.CreateContext();
        var wallets = await db.Wallet.AsNoTracking().Include(w => w.User).ToListAsync();
        decimal BalanceOf(string email) => wallets.Single(w => w.User.Email == email).AvailableBalance;

        // Alice 1000 + 5*50 - 5*40 - 6*15 + 6*9 + 4*5 = 1034, Bob 1000 + 150 - 125 + 90 - 72 - 20 = 1023, Carol 1068.
        Assert.Equal(1034m, BalanceOf(Alice));
        Assert.Equal(1023m, BalanceOf(Bob));
        Assert.Equal(1068m, BalanceOf(Carol));
        Assert.Equal(3000m + 500m - 375m, wallets.Sum(w => w.AvailableBalance)); // start + deposits - withdrawals

        var transactions = await db.Transaction.AsNoTracking().ToListAsync();
        Assert.Equal(52, transactions.Count);
        Assert.Equal(15, transactions.Count(t => t.Type == TransactionType.Deposit));
        Assert.Equal(15, transactions.Count(t => t.Type == TransactionType.Withdrawal));
        Assert.Equal(22, transactions.Count(t => t.Type == TransactionType.Transfer));
        Assert.Equal(52, transactions.Select(t => t.ReferenceNumber).Distinct().Count());

        var entries = await db.LedgerEntry.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(15 + 15 + 2 * 22, entries.Count);
        var entriesByTransaction = entries.ToLookup(e => e.TransactionId);
        foreach (var transaction in transactions)
            Assert.Equal(transaction.Type == TransactionType.Transfer ? 2 : 1, entriesByTransaction[transaction.Id].Count());

        // Money never appears or disappears: credits minus debits across the whole ledger = deposits minus withdrawals.
        Assert.Equal(500m - 375m, entries.Sum(e => e.Direction == LedgerEntryDirection.Credit ? e.Amount : -e.Amount));

        // Each wallet's ledger, in order, reproduces every BalanceAfter and ends at the wallet's balance.
        foreach (var wallet in wallets)
            AssertLedgerReplays(entries.Where(e => e.WalletId == wallet.Id), start: 1000m, expectedFinal: wallet.AvailableBalance);
    }

    // ------------------------------------------------------------ same key, at the same time

    [Fact]
    public async Task The_same_key_used_at_the_same_time_for_a_deposit_and_a_withdrawal_executes_only_one()
    {
        await using var env = await StartAsync((Alice, "01234567890", 500m));

        var responses = await Task.WhenAll(
            PostAsync(env[Alice], DepositUrl, Body(100m), "same-key"),
            PostAsync(env[Alice], WithdrawUrl, Body(100m), "same-key"));

        Assert.Equal(new[] { 201, 422 }, responses.Select(r => (int)r.StatusCode).Order().ToArray());
        var depositWon = responses[0].StatusCode == HttpStatusCode.Created;
        Assert.Equal((depositWon ? 600m : 400m, 1, 1), await SnapshotAsync(env.App, Alice));
    }

    [Fact]
    public async Task The_same_key_used_at_the_same_time_with_different_amounts_executes_only_one()
    {
        await using var env = await StartAsync((Alice, "01234567890", 500m));
        var amounts = new[] { 100m, 200m };

        var responses = await Task.WhenAll(amounts.Select(a => PostAsync(env[Alice], DepositUrl, Body(a), "same-key")));

        Assert.Equal(new[] { 201, 422 }, responses.Select(r => (int)r.StatusCode).Order().ToArray());
        var winner = Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.Created);
        var loser = responses[1 - winner];
        var detail = (await loser.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Contains("Idempotency-Key", detail);
        Assert.Equal((500m + amounts[winner], 1, 1), await SnapshotAsync(env.App, Alice));
    }
    [Fact]
    public async Task Mixed_workload_with_duplicate_requests_executes_every_operation_exactly_once()
    {
        await using var env = await StartAsync(
            (Alice, "01234567890", 1000m), (Bob, "01234567891", 1000m), (Carol, "01234567892", 1000m));

        var ops = new List<Op>();
        void Add(int count, string from, string kind, string? to, decimal amount)
        {
            for (var i = 0; i < count; i++)
                ops.Add(new Op(from, kind, to, amount, $"dup-{ops.Count}"));
        }
        Add(4, Alice, "deposit", null, 50m);
        Add(4, Carol, "deposit", null, 20m);
        Add(4, Bob, "withdraw", null, 25m);
        Add(4, Alice, "transfer", Bob, 15m);
        Add(4, Bob, "transfer", Carol, 12m);
        Add(4, Carol, "transfer", Alice, 9m);

        // 24 operations, each sent 3 times at the same moment with the same key: 72 requests.
        var rng = new Random(20261201);
        var requests = ops.SelectMany(op => Enumerable.Repeat(op, 3)).OrderBy(_ => rng.Next()).ToList();
        var responses = await Task.WhenAll(requests.Select(op => SendAsync(env, op)).ToList());

        // Per key: exactly one request executed (201); the other two are replays (200 + header).
        foreach (var group in requests.Zip(responses).GroupBy(pair => pair.First.Key))
        {
            Assert.Equal(new[] { 200, 200, 201 }, group.Select(p => (int)p.Second.StatusCode).Order().ToArray());
            foreach (var replay in group.Where(p => p.Second.StatusCode == HttpStatusCode.OK))
                Assert.Equal("true", replay.Second.Headers.GetValues("Idempotent-Replayed").Single());
        }

        await using var db = env.App.Db.CreateContext();
        var wallets = await db.Wallet.AsNoTracking().Include(w => w.User).ToListAsync();
        decimal BalanceOf(string email) => wallets.Single(w => w.User.Email == email).AvailableBalance;

        // Each operation ran once: Alice 1000+4*50-4*15+4*9, Bob 1000-4*25+4*15-4*12, Carol 1000+4*20+4*12-4*9.
        Assert.Equal(1176m, BalanceOf(Alice));
        Assert.Equal(912m, BalanceOf(Bob));
        Assert.Equal(1092m, BalanceOf(Carol));
        Assert.Equal(3000m + 280m - 100m, wallets.Sum(w => w.AvailableBalance));

        var transactions = await db.Transaction.AsNoTracking().ToListAsync();
        Assert.Equal(24, transactions.Count);
        Assert.Equal(24, transactions.Select(t => t.ReferenceNumber).Distinct().Count());
        Assert.Equal(24, transactions.Select(t => (t.InitiatedByUserId, t.IdempotencyKey)).Distinct().Count());
        Assert.Equal(8, transactions.Count(t => t.Type == TransactionType.Deposit));
        Assert.Equal(4, transactions.Count(t => t.Type == TransactionType.Withdrawal));
        Assert.Equal(12, transactions.Count(t => t.Type == TransactionType.Transfer));

        var entries = await db.LedgerEntry.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(8 + 4 + 2 * 12, entries.Count);
        var entriesByTransaction = entries.ToLookup(e => e.TransactionId);
        foreach (var transaction in transactions)
            Assert.Equal(transaction.Type == TransactionType.Transfer ? 2 : 1, entriesByTransaction[transaction.Id].Count());
        Assert.Equal(280m - 100m, entries.Sum(e => e.Direction == LedgerEntryDirection.Credit ? e.Amount : -e.Amount));

        foreach (var wallet in wallets)
            AssertLedgerReplays(entries.Where(e => e.WalletId == wallet.Id), start: 1000m, expectedFinal: wallet.AvailableBalance);
    }
    [Theory]
    [InlineData("withdraw")]
    [InlineData("transfer")]
    public async Task The_same_key_used_at_the_same_time_with_different_amounts_executes_only_one_for_withdraw_and_transfer(string kind)
    {
        await using var env = await StartAsync((Alice, "01234567890", 500m), (Bob, "01234567891", 100m));
        var amounts = new[] { 100m, 200m };

        var responses = await Task.WhenAll(amounts.Select(amount =>
            SendAsync(env, new Op(Alice, kind, kind == "transfer" ? Bob : null, amount, "same-key"))));

        Assert.Equal(new[] { 201, 422 }, responses.Select(r => (int)r.StatusCode).Order().ToArray());
        var winner = Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.Created);
        var loser = (await responses[1 - winner].Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Contains("Idempotency-Key", loser);

        var amount = amounts[winner];
        var alice = await SnapshotAsync(env.App, Alice);
        Assert.Equal(500m - amount, alice.Balance);
        Assert.Equal(1, alice.Transactions);
        Assert.Equal(kind == "transfer" ? 2 : 1, alice.LedgerEntries);
        Assert.Equal(kind == "transfer" ? 100m + amount : 100m, (await SnapshotAsync(env.App, Bob)).Balance);
    }
}