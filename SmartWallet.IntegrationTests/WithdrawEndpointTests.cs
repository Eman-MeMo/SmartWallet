using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Enums;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class WithdrawEndpointTests
{
    private const string WithdrawUrl = "/api/wallet/withdraw";
    private const string DepositUrl = "/api/wallet/deposit";
    private const string Email = "a@example.com";

    /// <summary>App + logged-in user whose wallet holds <paramref name="balance"/>.</summary>
    private static async Task<(TestApp App, HttpClient Client)> StartAsync(decimal balance, bool allowDatabaseTriggers = false)
    {
        var app = await TestApp.CreateAsync(allowDatabaseTriggers: allowDatabaseTriggers);
        var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Email);
        await SetBalanceAsync(app, Email, balance);
        return (app, client);
    }

    [Fact]
    public async Task Withdraw_requires_authentication()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, WithdrawUrl, Body(10m), "k1")).StatusCode);
    }

    [Fact]
    public async Task Withdraw_without_a_csrf_token_is_rejected()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, WithdrawUrl, Body(10m), "k1")).StatusCode);
        Assert.Equal((500m, 0, 0), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Successful_withdrawal_updates_balance_and_writes_transaction_and_ledger_entry()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        var response = await PostAsync(client, WithdrawUrl, Body(120.50m, "Rent"), "key-1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Idempotent-Replayed"));
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("TXN-", json.GetProperty("referenceNumber").GetString());
        Assert.Equal("Withdrawal", json.GetProperty("type").GetString());
        Assert.Equal("Completed", json.GetProperty("status").GetString());
        Assert.Equal(120.50m, json.GetProperty("amount").GetDecimal());
        Assert.Equal("EGP", json.GetProperty("currencyCode").GetString());
        Assert.Equal(379.50m, json.GetProperty("balanceAfter").GetDecimal());
        Assert.Equal("Rent", json.GetProperty("description").GetString());

        await using var db = app.Db.CreateContext();
        var wallet = await db.Wallet.SingleAsync();
        Assert.Equal(379.50m, wallet.AvailableBalance);

        var transaction = await db.Transaction.SingleAsync();
        Assert.Equal(TransactionType.Withdrawal, transaction.Type);
        Assert.Equal(TransacStatus.Completed, transaction.Status);
        Assert.Equal(wallet.Id, transaction.SourceWalletId);
        Assert.Null(transaction.DestinationWalletId);
        Assert.Equal(wallet.UserId, transaction.InitiatedByUserId);

        var entry = await db.LedgerEntry.SingleAsync();
        Assert.Equal(LedgerEntryDirection.Debit, entry.Direction);
        Assert.Equal(120.50m, entry.Amount);
        Assert.Equal(379.50m, entry.BalanceAfter);
        Assert.Equal(transaction.Id, entry.TransactionId);

        var me = await client.GetFromJsonAsync<JsonElement>("/api/wallet/me");
        Assert.Equal(379.50m, me.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task Withdrawing_the_exact_balance_leaves_zero()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        var response = await PostAsync(client, WithdrawUrl, Body(500m), "k1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal((0m, 1, 1), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Insufficient_balance_returns_422_and_creates_nothing()
    {
        var (app, client) = await StartAsync(100m);
        await using var _ = app; using var __ = client;

        var response = await PostAsync(client, WithdrawUrl, Body(100.01m), "k1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((100m, 0, 0), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task A_rejected_withdrawal_does_not_consume_the_idempotency_key()
    {
        var (app, client) = await StartAsync(100m);
        await using var _ = app; using var __ = client;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(client, WithdrawUrl, Body(150m), "w-key")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, DepositUrl, Body(100m), "d-key")).StatusCode);

        var retry = await PostAsync(client, WithdrawUrl, Body(150m), "w-key"); // balance is 200 now

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal(50m, (await SnapshotAsync(app, Email)).Balance);
    }

    [Fact]
    public async Task Withdraw_without_an_idempotency_key_is_rejected()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, WithdrawUrl, Body(10m), key: null)).StatusCode);
        Assert.Equal((500m, 0, 0), await SnapshotAsync(app, Email));
    }

    [Theory]
    [InlineData("{\"amount\": 0}")]
    [InlineData("{\"amount\": -5}")]
    [InlineData("{\"amount\": 10.005}")]
    [InlineData("{\"amount\": 1000000.01}")]
    [InlineData("{}")]
    [InlineData("{\"amount\": \"abc\"}")]
    public async Task Withdraw_with_an_invalid_amount_is_rejected_and_nothing_changes(string json)
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, WithdrawUrl, json, "k1")).StatusCode);
        Assert.Equal((500m, 0, 0), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Repeating_the_same_withdrawal_does_not_deduct_twice()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        var first = await PostAsync(client, WithdrawUrl, Body(100m), "same-key");
        var second = await PostAsync(client, WithdrawUrl, Body(100m), "same-key");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replayed").Single());
        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>();
        var secondJson = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(firstJson.GetProperty("referenceNumber").GetString(), secondJson.GetProperty("referenceNumber").GetString());
        Assert.Equal(400m, secondJson.GetProperty("balanceAfter").GetDecimal());

        Assert.Equal((400m, 1, 1), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Replay_still_works_after_the_balance_dropped_below_the_amount()
    {
        var (app, client) = await StartAsync(100m);
        await using var _ = app; using var __ = client;
        await PostAsync(client, WithdrawUrl, Body(100m), "k1"); // balance is 0 now

        var replay = await PostAsync(client, WithdrawUrl, Body(100m), "k1");

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var json = await replay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0m, json.GetProperty("balanceAfter").GetDecimal());
        Assert.Equal((0m, 1, 1), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Same_key_with_different_data_is_rejected_and_deducts_only_once()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;
        await PostAsync(client, WithdrawUrl, Body(100m), "same-key");

        var response = await PostAsync(client, WithdrawUrl, Body(200m), "same-key");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((400m, 1, 1), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task A_deposit_key_reused_for_a_withdrawal_is_rejected()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;
        await PostAsync(client, DepositUrl, Body(100m), "same-key");

        var response = await PostAsync(client, WithdrawUrl, Body(100m), "same-key");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((600m, 1, 1), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Withdraw_from_a_frozen_wallet_is_rejected_and_nothing_changes()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;
        await using (var db = app.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync()).Status = WalletStatus.Frozen;
            await db.SaveChangesAsync();
        }

        var response = await PostAsync(client, WithdrawUrl, Body(10m), "k1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((500m, 0, 0), await SnapshotAsync(app, Email));
    }

    [Fact]
    public async Task Withdraw_for_a_user_without_a_wallet_gets_404()
    {
        var (app, client) = await StartAsync(0m);
        await using var _ = app; using var __ = client;
        await using (var db = app.Db.CreateContext())
        {
            db.Wallet.Remove(await db.Wallet.SingleAsync());
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, WithdrawUrl, Body(10m), "k1")).StatusCode);
    }

    // ------------------------------------------------------------ concurrency

    [Fact]
    public async Task Two_concurrent_withdrawals_of_400_from_500_only_one_succeeds()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        var responses = await Task.WhenAll(
            PostAsync(client, WithdrawUrl, Body(400m), "w-1"),
            PostAsync(client, WithdrawUrl, Body(400m), "w-2"));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

        await using var db = app.Db.CreateContext();
        Assert.Equal(100m, (await db.Wallet.SingleAsync()).AvailableBalance);
        Assert.Equal(TransactionType.Withdrawal, (await db.Transaction.SingleAsync()).Type);
        var entry = await db.LedgerEntry.SingleAsync();
        Assert.Equal(LedgerEntryDirection.Debit, entry.Direction);
        Assert.Equal(400m, entry.Amount);
        Assert.Equal(100m, entry.BalanceAfter);
    }

    [Fact]
    public async Task Ten_concurrent_withdrawals_of_100_from_500_succeed_exactly_five_times()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        var responses = await Task.WhenAll(
            Enumerable.Range(1, 10).Select(i => PostAsync(client, WithdrawUrl, Body(100m), $"w-{i}")));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

        await using var db = app.Db.CreateContext();
        Assert.Equal(0m, (await db.Wallet.SingleAsync()).AvailableBalance); // never negative
        Assert.Equal(5, await db.Transaction.CountAsync());
        var entries = await db.LedgerEntry.ToListAsync();
        Assert.Equal(500m, entries.Sum(e => e.Amount));          // balance reconciles with the ledger
        Assert.All(entries, e => Assert.True(e.BalanceAfter >= 0m));
    }

    [Fact]
    public async Task Parallel_withdrawals_with_the_same_key_deduct_only_once()
    {
        var (app, client) = await StartAsync(500m);
        await using var _ = app; using var __ = client;

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => PostAsync(client, WithdrawUrl, Body(100m), "same-key")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal((400m, 1, 1), await SnapshotAsync(app, Email));
    }

    // ------------------------------------------------------------ rollback

    [Fact]
    public async Task Failure_while_writing_the_ledger_entry_rolls_back_the_whole_withdrawal()
    {
        var (app, client) = await StartAsync(500m, allowDatabaseTriggers: true);
        await using var _ = app; using var __ = client;
        var before = await WalletFingerprintAsync(app);

        var trigger = FailureTrigger.LedgerInsert(app);
        await trigger.InstallAsync();

        var failed = await PostAsync(client, WithdrawUrl, Body(100m), "k1");

        // The debit and the Transaction row must have been rolled back too.
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal((500m, 0, 0), await SnapshotAsync(app, Email));

        var firing = trigger.AssertFiredExactlyOnce();
        Assert.Equal(1, firing.Count("transactions"));
        Assert.Equal(0, firing.Count("ledgerEntries"));
        Assert.Equal(before, await WalletFingerprintAsync(app));

        await trigger.DropAsync();

        var retry = await PostAsync(client, WithdrawUrl, Body(100m), "k1"); // the failed attempt left nothing behind

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((400m, 1, 1), await SnapshotAsync(app, Email));
    }
}