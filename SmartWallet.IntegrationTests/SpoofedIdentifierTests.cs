using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Enums;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

/// <summary>Alice tries to act on Bob's wallet by naming it in the body, the query string, headers and routes.</summary>
public class SpoofedIdentifierTests
{
    private const string Alice = "a@example.com";
    private const string Bob = "b@example.com";

    private sealed class Env : IAsyncDisposable
    {
        public required TestApp App { get; init; }
        public required HttpClient AliceClient { get; init; }
        public required HttpClient BobClient { get; init; }
        public required Guid AliceUserId { get; init; }
        public required Guid BobUserId { get; init; }
        public required int AliceWalletId { get; init; }
        public required int BobWalletId { get; init; }

        public async ValueTask DisposeAsync()
        {
            AliceClient.Dispose();
            BobClient.Dispose();
            await App.DisposeAsync();
        }
    }

    private static async Task<Env> StartAsync(decimal alice = 500m, decimal bob = 100m)
    {
        var app = await TestApp.CreateAsync();
        var aliceClient = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        var bobClient = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        await SetBalanceAsync(app, Alice, alice);
        await SetBalanceAsync(app, Bob, bob);

        await using var db = app.Db.CreateContext();
        var aliceWallet = await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == Alice);
        var bobWallet = await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == Bob);
        return new Env
        {
            App = app,
            AliceClient = aliceClient,
            BobClient = bobClient,
            AliceUserId = aliceWallet.UserId,
            BobUserId = bobWallet.UserId,
            AliceWalletId = aliceWallet.Id,
            BobWalletId = bobWallet.Id
        };
    }

    /// <summary>The body plus every field a client could use to name someone else's wallet or user, all pointing at Bob.</summary>
    private static string BodyWithBobsIds(Env env, Dictionary<string, object?> body)
    {
        var all = new Dictionary<string, object?>(body)
        {
            ["userId"] = env.BobUserId,
            ["walletId"] = env.BobWalletId,
            ["sourceWalletId"] = env.BobWalletId,
            ["destinationWalletId"] = env.BobWalletId,
            ["recipientWalletId"] = env.BobWalletId,
            ["recipientUserId"] = env.BobUserId,
            ["initiatedByUserId"] = env.BobUserId,
            ["ownerId"] = env.BobUserId
        };
        return JsonSerializer.Serialize(all);
    }

    private static async Task<HttpResponseMessage> PostSpoofedAsync(Env env, string path, string json, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}?userId={env.BobUserId}&walletId={env.BobWalletId}")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Idempotency-Key", key);
        request.Headers.TryAddWithoutValidation("X-User-Id", env.BobUserId.ToString());
        request.Headers.TryAddWithoutValidation("X-Wallet-Id", env.BobWalletId.ToString());
        return await env.AliceClient.SendAsync(request);
    }

    [Fact]
    public async Task Extra_identifier_fields_are_ignored_by_deposit_withdraw_and_transfer()
    {
        await using var env = await StartAsync();

        // Deposit "into Bob's wallet": it goes to Alice's.
        var deposit = await PostSpoofedAsync(env, "/api/wallet/deposit",
            BodyWithBobsIds(env, new() { ["amount"] = 50m }), "d1");
        Assert.Equal(HttpStatusCode.Created, deposit.StatusCode);
        Assert.Equal(550m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(100m, (await SnapshotAsync(env.App, Bob)).Balance);

        // Withdraw "from Bob's wallet": it comes out of Alice's.
        var withdraw = await PostSpoofedAsync(env, "/api/wallet/withdraw",
            BodyWithBobsIds(env, new() { ["amount"] = 20m }), "w1");
        Assert.Equal(HttpStatusCode.Created, withdraw.StatusCode);
        Assert.Equal(530m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(100m, (await SnapshotAsync(env.App, Bob)).Balance);

        // Transfer to Bob while claiming Bob is the source: Alice is still the sender.
        var transfer = await PostSpoofedAsync(env, "/api/wallet/transfer",
            BodyWithBobsIds(env, new() { ["recipientEmail"] = Bob, ["amount"] = 10m }), "t1");
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);
        Assert.Equal(520m, (await SnapshotAsync(env.App, Alice)).Balance);
        Assert.Equal(110m, (await SnapshotAsync(env.App, Bob)).Balance);

        await using var db = env.App.Db.CreateContext();
        var transactions = await db.Transaction.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        Assert.Equal(3, transactions.Count);
        Assert.All(transactions, t => Assert.Equal(env.AliceUserId, t.InitiatedByUserId)); // never Bob

        Assert.Equal((TransactionType.Deposit, (int?)null, (int?)env.AliceWalletId),
            (transactions[0].Type, transactions[0].SourceWalletId, transactions[0].DestinationWalletId));
        Assert.Equal((TransactionType.Withdrawal, (int?)env.AliceWalletId, (int?)null),
            (transactions[1].Type, transactions[1].SourceWalletId, transactions[1].DestinationWalletId));
        Assert.Equal((TransactionType.Transfer, (int?)env.AliceWalletId, (int?)env.BobWalletId),
            (transactions[2].Type, transactions[2].SourceWalletId, transactions[2].DestinationWalletId));
    }

    [Fact]
    public async Task Naming_someone_else_as_the_destination_cannot_turn_a_transfer_into_a_self_transfer_bypass()
    {
        await using var env = await StartAsync();

        // Alice names herself as the recipient while the extra fields point at Bob: still a self-transfer.
        var response = await PostSpoofedAsync(env, "/api/wallet/transfer",
            BodyWithBobsIds(env, new() { ["recipientEmail"] = Alice, ["amount"] = 10m }), "t1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal((500m, 0, 0), await SnapshotAsync(env.App, Alice));
        Assert.Equal(100m, (await SnapshotAsync(env.App, Bob)).Balance);
    }

    [Fact]
    public async Task Query_string_and_header_identifiers_do_not_change_whose_data_is_read()
    {
        await using var env = await StartAsync();
        var aliceDeposit = await PostAsync(env.AliceClient, "/api/wallet/deposit", Body(10m), "a1");
        var bobDeposit = await PostAsync(env.BobClient, "/api/wallet/deposit", Body(20m), "b1");
        var aliceRef = (await aliceDeposit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("referenceNumber").GetString();
        var bobRef = (await bobDeposit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("referenceNumber").GetString();
        var spoof = $"userId={env.BobUserId}&walletId={env.BobWalletId}&ownerId={env.BobUserId}";

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/wallet/me?{spoof}");
        meRequest.Headers.TryAddWithoutValidation("X-User-Id", env.BobUserId.ToString());
        var me = await (await env.AliceClient.SendAsync(meRequest)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(510m, me.GetProperty("availableBalance").GetDecimal());   // Alice's, not Bob's 120

        var list = await env.AliceClient.GetFromJsonAsync<JsonElement>($"/api/wallet/transactions?{spoof}");
        var references = list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("referenceNumber").GetString()).ToArray();
        Assert.Equal(new[] { aliceRef }, references);                          // only Alice's own transaction
        Assert.DoesNotContain(bobRef, references);

        Assert.Equal(HttpStatusCode.NotFound, (await env.AliceClient.GetAsync($"/api/wallet/transactions/{bobRef}?{spoof}")).StatusCode);
    }

    [Fact]
    public async Task Guessing_routes_that_name_a_wallet_or_a_user_finds_nothing()
    {
        await using var env = await StartAsync();
        await using var db = env.App.Db.CreateContext();
        var bobsTransactionId = await db.Transaction.AsNoTracking().Select(t => (int?)t.Id).FirstOrDefaultAsync() ?? 1;

        var attempts = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Get, $"/api/wallet/{env.BobWalletId}"),
            (HttpMethod.Get, $"/api/wallet/{env.BobWalletId}/transactions"),
            (HttpMethod.Get, $"/api/wallet/{env.BobUserId}"),
            (HttpMethod.Get, $"/api/wallet/users/{env.BobUserId}"),
            (HttpMethod.Get, $"/api/wallet/by-user/{env.BobUserId}"),
            (HttpMethod.Post, $"/api/wallet/{env.BobWalletId}/deposit"),
            (HttpMethod.Post, $"/api/wallet/{env.BobWalletId}/withdraw"),
            (HttpMethod.Get, $"/api/wallet/transactions/{bobsTransactionId}"),   // a numeric id is not a reference
            (HttpMethod.Put, "/api/wallet/me"),
            (HttpMethod.Delete, "/api/wallet/me"),
            (HttpMethod.Patch, "/api/wallet/me"),
            (HttpMethod.Get, "/api/wallet/deposit"),
            (HttpMethod.Delete, "/api/wallet/transactions")
        };

        foreach (var (method, path) in attempts)
        {
            using var request = new HttpRequestMessage(method, path);
            if (method != HttpMethod.Get)
                request.Content = new StringContent("{\"amount\":10}", Encoding.UTF8, "application/json");
            using var response = await env.AliceClient.SendAsync(request);

            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed,
                $"{method} {path} returned {(int)response.StatusCode}.");
        }

        Assert.Equal((500m, 0, 0), await SnapshotAsync(env.App, Alice));
        Assert.Equal(100m, (await SnapshotAsync(env.App, Bob)).Balance);
    }
}