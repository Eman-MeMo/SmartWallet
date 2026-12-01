using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Enums;

namespace SmartWallet.IntegrationTests;

public class DepositEndpointTests
{
    private static string Body(decimal amount, string? description = null)
        => JsonSerializer.Serialize(new { amount, description });

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string json, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/wallet/deposit")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (key is not null)
            request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static async Task<(decimal Balance, int Transactions, int LedgerEntries)> SnapshotAsync(TestApp app, string email)
    {
        await using var db = app.Db.CreateContext();
        var wallet = await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == email);
        return (wallet.AvailableBalance, await db.Transaction.CountAsync(), await db.LedgerEntry.CountAsync());
    }

    [Fact]
    public async Task Deposit_requires_authentication()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, Body(10m), "k1")).StatusCode);
    }

    [Fact]
    public async Task Deposit_without_a_csrf_token_is_rejected()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, Body(10m), "k1")).StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Successful_deposit_updates_balance_and_writes_transaction_and_ledger_entry()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        var response = await PostAsync(client, Body(100m, "First deposit"), "key-1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Idempotent-Replayed"));
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("TXN-", json.GetProperty("referenceNumber").GetString());
        Assert.Equal("Deposit", json.GetProperty("type").GetString());
        Assert.Equal("Completed", json.GetProperty("status").GetString());
        Assert.Equal(100m, json.GetProperty("amount").GetDecimal());
        Assert.Equal("EGP", json.GetProperty("currencyCode").GetString());
        Assert.Equal(100m, json.GetProperty("balanceAfter").GetDecimal());
        Assert.Equal("First deposit", json.GetProperty("description").GetString());

        await using var db = app.Db.CreateContext();
        var wallet = await db.Wallet.SingleAsync();
        Assert.Equal(100m, wallet.AvailableBalance);

        var transaction = await db.Transaction.SingleAsync();
        Assert.Equal(TransactionType.Deposit, transaction.Type);
        Assert.Equal(TransacStatus.Completed, transaction.Status);
        Assert.Equal(wallet.Id, transaction.DestinationWalletId);
        Assert.Null(transaction.SourceWalletId);
        Assert.Equal(wallet.UserId, transaction.InitiatedByUserId);

        var entry = await db.LedgerEntry.SingleAsync();
        Assert.Equal(LedgerEntryDirection.Credit, entry.Direction);
        Assert.Equal(100m, entry.Amount);
        Assert.Equal(100m, entry.BalanceAfter);
        Assert.Equal(transaction.Id, entry.TransactionId);

        var me = await client.GetFromJsonAsync<JsonElement>("/api/wallet/me");
        Assert.Equal(100m, me.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task Deposit_without_an_idempotency_key_is_rejected()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, Body(10m), key: null)).StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("a/b")]
    [InlineData("semi;colon")]
    public async Task Deposit_with_a_malformed_idempotency_key_is_rejected(string key)
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, Body(10m), key)).StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));
    }

    [Theory]
    [InlineData("{\"amount\": 0}")]
    [InlineData("{\"amount\": -5}")]
    [InlineData("{\"amount\": 10.005}")]
    [InlineData("{\"amount\": 1000000.01}")]
    [InlineData("{}")]
    [InlineData("{\"amount\": \"abc\"}")]
    public async Task Deposit_with_an_invalid_amount_is_rejected_and_nothing_changes(string json)
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, json, "k1")).StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Deposit_with_a_too_long_description_is_rejected()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, Body(10m, new string('x', 251)), "k1")).StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Repeating_the_same_request_does_not_deposit_twice()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        var first = await PostAsync(client, Body(100m), "same-key");
        var second = await PostAsync(client, Body(100m), "same-key");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replayed").Single());

        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>();
        var secondJson = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(firstJson.GetProperty("referenceNumber").GetString(), secondJson.GetProperty("referenceNumber").GetString());
        Assert.Equal(100m, secondJson.GetProperty("balanceAfter").GetDecimal());

        Assert.Equal((100m, 1, 1), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Same_key_with_different_data_is_rejected_and_nothing_changes()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");
        await PostAsync(client, Body(100m), "same-key");

        var response = await PostAsync(client, Body(999m), "same-key");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((100m, 1, 1), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Two_users_can_use_the_same_idempotency_key()
    {
        await using var app = await TestApp.CreateAsync();
        using var clientA = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com", "01234567890");
        using var clientB = await AuthTestHelper.CreateLoggedInClientAsync(app, "b@example.com", "01234567891");

        var a = await PostAsync(clientA, Body(100m), "shared-key");
        var b = await PostAsync(clientB, Body(50m), "shared-key");

        Assert.Equal(HttpStatusCode.Created, a.StatusCode);
        Assert.Equal(HttpStatusCode.Created, b.StatusCode);
        Assert.Equal(100m, (await SnapshotAsync(app, "a@example.com")).Balance);
        Assert.Equal(50m, (await SnapshotAsync(app, "b@example.com")).Balance);
    }

    [Fact]
    public async Task Deposit_into_a_frozen_wallet_is_rejected_and_nothing_changes()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");
        await using (var db = app.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync()).Status = WalletStatus.Frozen;
            await db.SaveChangesAsync();
        }

        var response = await PostAsync(client, Body(100m), "k1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Deposit_for_a_user_without_a_wallet_gets_404()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");
        await using (var db = app.Db.CreateContext())
        {
            db.Wallet.Remove(await db.Wallet.SingleAsync());
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, Body(10m), "k1")).StatusCode);
    }

    [Fact]
    public async Task Parallel_requests_with_the_same_key_deposit_only_once()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostAsync(client, Body(100m), "same-key")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal((100m, 1, 1), await SnapshotAsync(app, "a@example.com"));
    }

    [Fact]
    public async Task Parallel_deposits_with_different_keys_do_not_lose_updates()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        var responses = await Task.WhenAll(Enumerable.Range(1, 10).Select(i => PostAsync(client, Body(10m), $"parallel-{i}")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal((100m, 10, 10), await SnapshotAsync(app, "a@example.com"));
    }
    [Fact]
    public async Task Failure_while_writing_the_ledger_entry_rolls_back_the_whole_deposit()
    {
        await using var app = await TestApp.CreateAsync(allowDatabaseTriggers: true);
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");
        var before = await WalletApiTestHelper.WalletFingerprintAsync(app);

        // Make every LedgerEntry insert fail.
        var trigger = FailureTrigger.LedgerInsert(app);
        await trigger.InstallAsync();

        var failed = await PostAsync(client, Body(100m), "k1");

        // The wallet update and the Transaction row must have been rolled back too.
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal((0m, 0, 0), await SnapshotAsync(app, "a@example.com"));

        // The trigger fired once at the ledger insert; the Transaction row already existed at that moment...
        var firing = trigger.AssertFiredExactlyOnce();
        Assert.Equal(1, firing.Count("transactions"));
        Assert.Equal(0, firing.Count("ledgerEntries"));
        // ...yet the wallet is byte-for-byte as before (balance, status and RowVersion).
        Assert.Equal(before, await WalletApiTestHelper.WalletFingerprintAsync(app));

        await trigger.DropAsync();

        var retry = await PostAsync(client, Body(100m), "k1"); // the failed attempt left nothing behind

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((100m, 1, 1), await SnapshotAsync(app, "a@example.com"));
    }
}