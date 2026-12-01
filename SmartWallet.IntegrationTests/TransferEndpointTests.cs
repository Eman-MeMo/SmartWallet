using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class TransferEndpointTests
{
    private const string TransferUrl = "/api/wallet/transfer";
    private const string DepositUrl = "/api/wallet/deposit";
    private const string WithdrawUrl = "/api/wallet/withdraw";
    private const string Alice = "a@example.com";
    private const string Bob = "b@example.com";

    private sealed class Env : IAsyncDisposable
    {
        public required TestApp App { get; init; }
        public required HttpClient AliceClient { get; init; }
        public required HttpClient BobClient { get; init; }

        public async ValueTask DisposeAsync()
        {
            AliceClient.Dispose();
            BobClient.Dispose();
            await App.DisposeAsync();
        }
    }

    /// <summary>Two logged-in users, each with the given balance.</summary>
    private static async Task<Env> StartAsync(decimal alice, decimal bob, bool allowDatabaseTriggers = false)
    {
        var app = await TestApp.CreateAsync(allowDatabaseTriggers: allowDatabaseTriggers);
        var aliceClient = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        var bobClient = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        await SetBalanceAsync(app, Alice, alice);
        await SetBalanceAsync(app, Bob, bob);
        return new Env { App = app, AliceClient = aliceClient, BobClient = bobClient };
    }

    private static string TransferBody(string? recipientEmail, decimal amount, string? description = null)
        => JsonSerializer.Serialize(new { recipientEmail, amount, description });

    private static Task<HttpResponseMessage> TransferAsync(HttpClient client, string? to, decimal amount, string? key, string? description = null)
        => PostAsync(client, TransferUrl, TransferBody(to, amount, description), key);

    private static async Task AssertNothingChangedAsync(Env env, decimal alice, decimal bob)
    {
        Assert.Equal((alice, 0, 0), await SnapshotAsync(env.App, Alice));
        Assert.Equal(bob, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    // ------------------------------------------------------------ basics

    [Fact]
    public async Task Transfer_requires_authentication()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.Unauthorized, (await TransferAsync(client, Bob, 10m, "k1")).StatusCode);
    }

    [Fact]
    public async Task Transfer_without_a_csrf_token_is_rejected()
    {
        await using var env = await StartAsync(500m, 100m);
        env.AliceClient.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        Assert.Equal(HttpStatusCode.BadRequest, (await TransferAsync(env.AliceClient, Bob, 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Successful_transfer_moves_money_and_writes_transaction_and_two_ledger_entries()
    {
        await using var env = await StartAsync(500m, 100m);

        var response = await TransferAsync(env.AliceClient, Bob, 120m, "key-1", "Dinner");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("TXN-", json.GetProperty("referenceNumber").GetString());
        Assert.Equal("Transfer", json.GetProperty("type").GetString());
        Assert.Equal("Completed", json.GetProperty("status").GetString());
        Assert.Equal(120m, json.GetProperty("amount").GetDecimal());
        Assert.Equal("EGP", json.GetProperty("currencyCode").GetString());
        Assert.Equal(380m, json.GetProperty("balanceAfter").GetDecimal()); // the sender's balance
        Assert.Equal("Dinner", json.GetProperty("description").GetString());

        await using var db = env.App.Db.CreateContext();
        var aliceWallet = await db.Wallet.SingleAsync(w => w.User.Email == Alice);
        var bobWallet = await db.Wallet.SingleAsync(w => w.User.Email == Bob);
        Assert.Equal(380m, aliceWallet.AvailableBalance);
        Assert.Equal(220m, bobWallet.AvailableBalance);

        var transaction = await db.Transaction.SingleAsync();
        Assert.Equal(TransactionType.Transfer, transaction.Type);
        Assert.Equal(TransacStatus.Completed, transaction.Status);
        Assert.Equal(aliceWallet.Id, transaction.SourceWalletId);
        Assert.Equal(bobWallet.Id, transaction.DestinationWalletId);
        Assert.Equal(aliceWallet.UserId, transaction.InitiatedByUserId);

        var entries = await db.LedgerEntry.ToListAsync();
        Assert.Equal(2, entries.Count);
        var debit = entries.Single(e => e.Direction == LedgerEntryDirection.Debit);
        Assert.Equal(aliceWallet.Id, debit.WalletId);
        Assert.Equal(120m, debit.Amount);
        Assert.Equal(380m, debit.BalanceAfter);
        var credit = entries.Single(e => e.Direction == LedgerEntryDirection.Credit);
        Assert.Equal(bobWallet.Id, credit.WalletId);
        Assert.Equal(120m, credit.Amount);
        Assert.Equal(220m, credit.BalanceAfter);
        Assert.All(entries, e => Assert.Equal(transaction.Id, e.TransactionId));

        // Each user sees their own new balance.
        var aliceMe = await env.AliceClient.GetFromJsonAsync<JsonElement>("/api/wallet/me");
        var bobMe = await env.BobClient.GetFromJsonAsync<JsonElement>("/api/wallet/me");
        Assert.Equal(380m, aliceMe.GetProperty("availableBalance").GetDecimal());
        Assert.Equal(220m, bobMe.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task Recipient_email_is_matched_ignoring_case()
    {
        await using var env = await StartAsync(500m, 100m);

        var response = await TransferAsync(env.AliceClient, "  B@EXAMPLE.COM ", 10m, "k1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(110m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Transferring_the_exact_balance_leaves_zero()
    {
        await using var env = await StartAsync(500m, 100m);

        Assert.Equal(HttpStatusCode.Created, (await TransferAsync(env.AliceClient, Bob, 500m, "k1")).StatusCode);

        Assert.Equal(0m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(600m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    // ------------------------------------------------------------ rejections

    [Fact]
    public async Task Insufficient_balance_returns_422_and_creates_nothing()
    {
        await using var env = await StartAsync(100m, 50m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await TransferAsync(env.AliceClient, Bob, 100.01m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 100m, 50m);
    }

    [Theory]
    [InlineData("a@example.com")]
    [InlineData("A@EXAMPLE.COM")]
    public async Task Transfer_to_yourself_returns_422_and_creates_nothing(string email)
    {
        await using var env = await StartAsync(500m, 100m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await TransferAsync(env.AliceClient, email, 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Transfer_between_different_currencies_returns_422_and_creates_nothing()
    {
        await using var env = await StartAsync(500m, 100m);
        await using (var db = env.App.Db.CreateContext())
        {
            var usd = new Currency { Code = "USD", Name = "US Dollar" };
            db.Currency.Add(usd);
            await db.SaveChangesAsync();
            (await db.Wallet.SingleAsync(w => w.User.Email == Bob)).CurrencyId = usd.Id;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await TransferAsync(env.AliceClient, Bob, 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Unknown_recipient_returns_404_and_creates_nothing()
    {
        await using var env = await StartAsync(500m, 100m);

        Assert.Equal(HttpStatusCode.NotFound, (await TransferAsync(env.AliceClient, "nobody@example.com", 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Deactivated_recipient_returns_404_and_creates_nothing()
    {
        await using var env = await StartAsync(500m, 100m);
        await using (var db = env.App.Db.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Email == Bob)).IsActive = false;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await TransferAsync(env.AliceClient, Bob, 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Frozen_recipient_looks_exactly_like_an_unknown_recipient()
    {
        await using var env = await StartAsync(500m, 100m);
        var unknown = await TransferAsync(env.AliceClient, "nobody@example.com", 10m, "k1");
        await using (var db = env.App.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync(w => w.User.Email == Bob)).Status = WalletStatus.Frozen;
            await db.SaveChangesAsync();
        }

        var frozen = await TransferAsync(env.AliceClient, Bob, 10m, "k2");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, frozen.StatusCode);
        var unknownDetail = (await unknown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        var frozenDetail = (await frozen.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Equal(unknownDetail, frozenDetail); // nothing reveals the recipient's wallet state
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Transfer_from_a_frozen_wallet_returns_422_and_creates_nothing()
    {
        await using var env = await StartAsync(500m, 100m);
        await using (var db = env.App.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync(w => w.User.Email == Alice)).Status = WalletStatus.Frozen;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await TransferAsync(env.AliceClient, Bob, 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    // ------------------------------------------------------------ validation

    [Fact]
    public async Task Transfer_without_an_idempotency_key_is_rejected()
    {
        await using var env = await StartAsync(500m, 100m);

        Assert.Equal(HttpStatusCode.BadRequest, (await TransferAsync(env.AliceClient, Bob, 10m, key: null)).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("Bob <b@example.com>")]
    [InlineData(null)]
    public async Task Transfer_with_a_missing_or_malformed_recipient_is_rejected(string? email)
    {
        await using var env = await StartAsync(500m, 100m);

        Assert.Equal(HttpStatusCode.BadRequest, (await TransferAsync(env.AliceClient, email, 10m, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("10.005")]
    [InlineData("1000000.01")]
    [InlineData("\"abc\"")]
    public async Task Transfer_with_an_invalid_amount_is_rejected_and_nothing_changes(string amountJson)
    {
        await using var env = await StartAsync(500m, 100m);
        var json = $"{{\"recipientEmail\": \"{Bob}\", \"amount\": {amountJson}}}";

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(env.AliceClient, TransferUrl, json, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    [Fact]
    public async Task Transfer_without_an_amount_is_rejected()
    {
        await using var env = await StartAsync(500m, 100m);
        var json = $"{{\"recipientEmail\": \"{Bob}\"}}";

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(env.AliceClient, TransferUrl, json, "k1")).StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);
    }

    // ------------------------------------------------------------ idempotency

    [Fact]
    public async Task Repeating_the_same_transfer_does_not_move_money_twice()
    {
        await using var env = await StartAsync(500m, 100m);

        var first = await TransferAsync(env.AliceClient, Bob, 100m, "same-key");
        var second = await TransferAsync(env.AliceClient, Bob, 100m, "same-key");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replayed").Single());
        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>();
        var secondJson = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(firstJson.GetProperty("referenceNumber").GetString(), secondJson.GetProperty("referenceNumber").GetString());
        Assert.Equal(400m, secondJson.GetProperty("balanceAfter").GetDecimal());

        Assert.Equal((400m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(200m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Same_key_with_a_different_amount_or_recipient_is_rejected()
    {
        await using var env = await StartAsync(500m, 100m);
        await TransferAsync(env.AliceClient, Bob, 100m, "same-key");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await TransferAsync(env.AliceClient, Bob, 200m, "same-key")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await TransferAsync(env.AliceClient, "carol@example.com", 100m, "same-key")).StatusCode);

        Assert.Equal((400m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(200m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task A_deposit_key_reused_for_a_transfer_is_rejected()
    {
        await using var env = await StartAsync(500m, 100m);
        await PostAsync(env.AliceClient, DepositUrl, Body(100m), "same-key");

        var response = await TransferAsync(env.AliceClient, Bob, 100m, "same-key");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(600m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(100m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Replay_still_works_after_the_recipient_was_deactivated()
    {
        await using var env = await StartAsync(500m, 100m);
        await TransferAsync(env.AliceClient, Bob, 100m, "same-key");
        await using (var db = env.App.Db.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Email == Bob)).IsActive = false;
            await db.SaveChangesAsync();
        }

        var replay = await TransferAsync(env.AliceClient, Bob, 100m, "same-key");

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
    }

    [Fact]
    public async Task Two_users_can_use_the_same_idempotency_key()
    {
        await using var env = await StartAsync(500m, 500m);

        var fromAlice = await TransferAsync(env.AliceClient, Bob, 100m, "shared-key");
        var fromBob = await TransferAsync(env.BobClient, Alice, 50m, "shared-key");

        Assert.Equal(HttpStatusCode.Created, fromAlice.StatusCode);
        Assert.Equal(HttpStatusCode.Created, fromBob.StatusCode);
        Assert.Equal(450m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(550m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    // ------------------------------------------------------------ concurrency

    [Fact]
    public async Task Two_concurrent_transfers_of_400_from_500_only_one_succeeds()
    {
        await using var env = await StartAsync(500m, 100m);

        var responses = await Task.WhenAll(
            TransferAsync(env.AliceClient, Bob, 400m, "t-1"),
            TransferAsync(env.AliceClient, Bob, 400m, "t-2"));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal((100m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(500m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Opposite_transfers_at_the_same_time_never_deadlock_and_conserve_the_money()
    {
        await using var env = await StartAsync(1000m, 1000m);

        var tasks = new List<Task<HttpResponseMessage>>();
        for (var i = 0; i < 10; i++)
        {
            tasks.Add(TransferAsync(env.AliceClient, Bob, 10m, $"ab-{i}"));
            tasks.Add(TransferAsync(env.BobClient, Alice, 10m, $"ba-{i}"));
        }
        var responses = await Task.WhenAll(tasks);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var alice = await SnapshotAsync(env.App, Alice);
        var bob = await SnapshotAsync(env.App, Bob);
        Assert.Equal(1000m, alice.Balance); // 10 out, 10 in
        Assert.Equal(1000m, bob.Balance);
        Assert.Equal(20, alice.Transactions);
        Assert.Equal(40, alice.LedgerEntries);

        // The ledger agrees with the balances.
        await using var db = env.App.Db.CreateContext();
        var aliceWalletId = (await db.Wallet.SingleAsync(w => w.User.Email == Alice)).Id;
        var entries = await db.LedgerEntry.Where(e => e.WalletId == aliceWalletId).ToListAsync();
        var net = entries.Sum(e => e.Direction == LedgerEntryDirection.Credit ? e.Amount : -e.Amount);
        Assert.Equal(0m, net);
    }

    [Fact]
    public async Task Many_transfers_in_one_direction_never_lose_or_create_money()
    {
        await using var env = await StartAsync(1000m, 0m);

        var responses = await Task.WhenAll(
            Enumerable.Range(1, 10).Select(i => TransferAsync(env.AliceClient, Bob, 100m, $"many-{i}")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(0m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(1000m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Eleven_concurrent_transfers_of_100_from_1000_succeed_exactly_ten_times()
    {
        await using var env = await StartAsync(1000m, 0m);

        var responses = await Task.WhenAll(
            Enumerable.Range(1, 11).Select(i => TransferAsync(env.AliceClient, Bob, 100m, $"eleven-{i}")));

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0m, (await SnapshotAsync(env.App, Alice)).Balance); // never negative
        Assert.Equal(1000m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Parallel_transfers_with_the_same_key_move_money_only_once()
    {
        await using var env = await StartAsync(500m, 100m);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => TransferAsync(env.AliceClient, Bob, 100m, "same-key")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal((400m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(200m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task A_transfer_and_a_withdrawal_racing_for_the_same_balance_only_one_wins()
    {
        await using var env = await StartAsync(500m, 100m);

        var responses = await Task.WhenAll(
            TransferAsync(env.AliceClient, Bob, 400m, "t-1"),
            PostAsync(env.AliceClient, WithdrawUrl, Body(400m), "w-1"));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(100m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(1, (await SnapshotAsync(env.App, Alice)).Transactions);
    }

    // ------------------------------------------------------------ 20 parallel transfers

    [Fact]
    public async Task Twenty_parallel_transfers_of_100_from_1000_succeed_exactly_ten_times()
    {
        await using var env = await StartAsync(1000m, 0m);

        var responses = await Task.WhenAll(
            Enumerable.Range(1, 20).Select(i => TransferAsync(env.AliceClient, Bob, 100m, $"twenty-{i}")));

        // Exactly 10 created and 10 rejected. Any 409 (retries exhausted) or 500 shows up in this comparison.
        var codes = responses.Select(r => (int)r.StatusCode).OrderBy(c => c).ToArray();
        Assert.Equal(Enumerable.Repeat(201, 10).Concat(Enumerable.Repeat(422, 10)).ToArray(), codes);

        // The 10 rejections are all "insufficient balance", not some other 422.
        foreach (var rejected in responses.Where(r => r.StatusCode == HttpStatusCode.UnprocessableEntity))
        {
            var detail = (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
            Assert.Equal("Insufficient balance.", detail);
        }

        Assert.Equal((0m, 10, 20), await SnapshotAsync(env.App, Alice)); // balance 0, 10 transactions, 20 ledger entries
        Assert.Equal(1000m, (await SnapshotAsync(env.App, Bob)).Balance);

        // The transfers were serialized: each saw a different balance, 900, 800 ... 0 (never negative).
        await using var db = env.App.Db.CreateContext();
        var entries = await db.LedgerEntry.AsNoTracking().ToListAsync();
        Assert.All(entries.GroupBy(e => e.TransactionId), g => Assert.Equal(2, g.Count()));
        Assert.Equal(
            Enumerable.Range(0, 10).Select(i => i * 100m),
            entries.Where(e => e.Direction == LedgerEntryDirection.Debit).Select(e => e.BalanceAfter).OrderBy(x => x));
        Assert.Equal(
            Enumerable.Range(1, 10).Select(i => i * 100m),
            entries.Where(e => e.Direction == LedgerEntryDirection.Credit).Select(e => e.BalanceAfter).OrderBy(x => x));
    }

    // ------------------------------------------------------------ asymmetric opposite transfers

    [Fact]
    public async Task Twenty_opposite_transfers_with_different_amounts_all_succeed_and_the_ledger_reconciles()
    {
        await using var env = await StartAsync(1000m, 1000m);

        var tasks = new List<Task<HttpResponseMessage>>();
        for (var i = 0; i < 10; i++)
        {
            tasks.Add(TransferAsync(env.AliceClient, Bob, 7m, $"ab-{i}"));   // Alice sends 7, ten times
            tasks.Add(TransferAsync(env.BobClient, Alice, 3m, $"ba-{i}"));   // Bob sends 3, ten times
        }
        var responses = await Task.WhenAll(tasks);

        Assert.Equal(Enumerable.Repeat(201, 20).ToArray(), responses.Select(r => (int)r.StatusCode).ToArray());

        // Alice: 1000 - 10*7 + 10*3 = 960.  Bob: 1000 + 10*7 - 10*3 = 1040.  A lost update would break these.
        Assert.Equal((960m, 20, 40), await SnapshotAsync(env.App, Alice));
        Assert.Equal(1040m, (await SnapshotAsync(env.App, Bob)).Balance);

        await using var db = env.App.Db.CreateContext();
        var aliceWallet = await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == Alice);
        var bobWallet = await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == Bob);
        Assert.Equal(960m, aliceWallet.AvailableBalance);
        Assert.Equal(1040m, bobWallet.AvailableBalance);

        var entries = await db.LedgerEntry.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(40, entries.Count);
        Assert.All(entries.GroupBy(e => e.TransactionId), g => Assert.Equal(2, g.Count()));

        var aliceEntries = entries.Where(e => e.WalletId == aliceWallet.Id).ToList();
        Assert.Equal(10, aliceEntries.Count(e => e.Direction == LedgerEntryDirection.Debit && e.Amount == 7m));
        Assert.Equal(10, aliceEntries.Count(e => e.Direction == LedgerEntryDirection.Credit && e.Amount == 3m));
        var bobEntries = entries.Where(e => e.WalletId == bobWallet.Id).ToList();
        Assert.Equal(10, bobEntries.Count(e => e.Direction == LedgerEntryDirection.Credit && e.Amount == 7m));
        Assert.Equal(10, bobEntries.Count(e => e.Direction == LedgerEntryDirection.Debit && e.Amount == 3m));

        // Replaying each wallet's entries in order reproduces every BalanceAfter and ends at the final balance.
        AssertLedgerReplays(aliceEntries, start: 1000m, expectedFinal: 960m);
        AssertLedgerReplays(bobEntries, start: 1000m, expectedFinal: 1040m);
    }

    private static void AssertLedgerReplays(IEnumerable<LedgerEntry> entriesInOrder, decimal start, decimal expectedFinal)
    {
        var running = start;
        foreach (var entry in entriesInOrder)
        {
            running += entry.Direction == LedgerEntryDirection.Credit ? entry.Amount : -entry.Amount;
            Assert.Equal(running, entry.BalanceAfter);
        }
        Assert.Equal(expectedFinal, running);
    }

    // ------------------------------------------------------------ atomicity and failure injection

    [Fact]
    public async Task Failure_in_the_middle_of_a_transfer_rolls_everything_back()
    {
        await using var env = await StartAsync(500m, 100m, allowDatabaseTriggers: true);
        var before = await WalletFingerprintAsync(env.App);

        // The debit side is processed first; make the credit side's ledger entry fail.
        var trigger = FailureTrigger.CreditLedgerInsert(env.App);
        await trigger.InstallAsync();

        var failed = await TransferAsync(env.AliceClient, Bob, 100m, "k1");

        // Neither wallet changed and no Transaction / LedgerEntry survived.
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);

        // Fired once at the credit entry; the Transaction row already existed at that moment.
        var firing = trigger.AssertFiredExactlyOnce();
        Assert.Equal(1, firing.Count("transactions"));
        Assert.True(firing.Count("ledgerEntries") >= 1, firing.Message);
        Assert.Equal(before, await WalletFingerprintAsync(env.App));

        await trigger.DropAsync();

        var retry = await TransferAsync(env.AliceClient, Bob, 100m, "k1"); // the failed attempt left nothing behind

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((400m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(200m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Theory]
    [InlineData("credit-wallet-update")]
    [InlineData("debit-ledger-entry-insert")]
    [InlineData("transaction-insert")]
    public async Task Failure_injected_into_a_transfer_rolls_everything_back_and_the_same_key_then_succeeds_exactly_once(
        string failurePoint)
    {
        await using var env = await StartAsync(500m, 100m, allowDatabaseTriggers: true);
        var before = await WalletFingerprintAsync(env.App);
        var trigger = FailureTrigger.ForTransferPoint(env.App, failurePoint);
        await trigger.InstallAsync();

        var failed = await TransferAsync(env.AliceClient, Bob, 100m, "k1");

        // Both balances unchanged, no Transaction and no LedgerEntry survived.
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await AssertNothingChangedAsync(env, 500m, 100m);

        // It failed at the statement we aimed at, and the wallets are byte-for-byte as before.
        var firing = trigger.AssertFiredExactlyOnce();
        await AssertFailedAtIntendedPointAsync(env, failurePoint, firing);
        Assert.Equal(before, await WalletFingerprintAsync(env.App));

        await trigger.DropAsync();

        // Same Idempotency-Key: the failed attempt left nothing behind, so it now succeeds.
        var retry = await TransferAsync(env.AliceClient, Bob, 100m, "k1");

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((400m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(200m, (await SnapshotAsync(env.App, Bob)).Balance);

        // ...and exactly once: another repeat is a replay and moves nothing.
        var repeat = await TransferAsync(env.AliceClient, Bob, 100m, "k1");

        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal("true", repeat.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal((400m, 1, 2), await SnapshotAsync(env.App, Alice));
        Assert.Equal(200m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    private static async Task AssertFailedAtIntendedPointAsync(Env env, string failurePoint, FailureTrigger.Firing firing)
    {
        switch (failurePoint)
        {
            case "credit-wallet-update":
                // AFTER UPDATE sees its own statement: the recipient already had the new balance inside the transaction.
                await using (var db = env.App.Db.CreateContext())
                {
                    var bobWalletId = (await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == Bob)).Id;
                    Assert.Equal(200m, firing.WalletBalances[bobWalletId]);
                }
                break;
            case "debit-ledger-entry-insert":
                Assert.Equal(1, firing.Count("transactions"));          // inserted before any ledger entry (foreign key)
                Assert.True(firing.Count("ledgerEntries") >= 1, firing.Message);
                break;
            case "transaction-insert":
                Assert.Equal(0, firing.Count("transactions"));          // INSTEAD OF: the insert never happened
                Assert.Equal(0, firing.Count("ledgerEntries"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(failurePoint));
        }
    }
}