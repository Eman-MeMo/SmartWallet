using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class RateLimitingTests
{
    private const string Alice = "a@example.com";
    private const string Bob = "b@example.com";

    private static readonly IReadOnlyDictionary<string, string?> LowLimits = new Dictionary<string, string?>
    {
        ["RateLimiting:MoneyPerMinute"] = "5",
        ["RateLimiting:ReadPerMinute"] = "3"
    };

    private static Task<HttpResponseMessage> Deposit(HttpClient client, string key)
        => PostAsync(client, "/api/wallet/deposit", Body(10m), key);

    private static void AssertThrottled(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var retryAfter = response.Headers.RetryAfter?.Delta;
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter!.Value.TotalSeconds, 1, 60);
    }

    [Fact]
    public async Task Money_operations_share_one_budget_per_user_and_a_throttled_request_never_runs()
    {
        await using var app = await TestApp.CreateAsync(settings: LowLimits);
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        await SetBalanceAsync(app, Alice, 500m);

        // Five money requests of any kind use up Alice's budget...
        Assert.Equal(HttpStatusCode.Created, (await Deposit(alice, "a1")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Deposit(alice, "a2")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(alice, "/api/wallet/withdraw", Body(5m), "a3")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(alice, "/api/wallet/transfer",
            JsonSerializer.Serialize(new { recipientEmail = Bob, amount = 5m }), "a4")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Deposit(alice, "a5")).StatusCode);

        // ...the sixth is refused, whatever it is, with a body and a Retry-After.
        var sixth = await Deposit(alice, "a6");
        AssertThrottled(sixth);
        var body = await sixth.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Too many requests.", body.GetProperty("title").GetString());
        AssertThrottled(await PostAsync(alice, "/api/wallet/withdraw", Body(5m), "a7"));

        // Bob has his own budget (this fails if the limiter ran before authentication and keyed everyone by IP).
        Assert.Equal(HttpStatusCode.Created, (await Deposit(bob, "b1")).StatusCode);
        // Reading is a different budget.
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync("/api/wallet/me")).StatusCode);

        // The throttled requests did nothing: 3 deposits... no: 3 deposits + 1 withdrawal + 1 transfer (Alice) + 1 deposit (Bob).
        await using var db = app.Db.CreateContext();
        Assert.Equal(6, await db.Transaction.CountAsync());
        Assert.Equal(0, await db.Transaction.CountAsync(t => t.IdempotencyKey == "a6" || t.IdempotencyKey == "a7"));
    }

    [Fact]
    public async Task Reads_share_one_budget_per_user_and_do_not_use_the_money_budget()
    {
        await using var app = await TestApp.CreateAsync(settings: LowLimits);
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");

        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync("/api/wallet/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync("/api/wallet/transactions")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync("/api/wallet/me")).StatusCode);

        AssertThrottled(await alice.GetAsync("/api/wallet/transactions/TXN-ANYTHING")); // the limiter answers before the lookup

        Assert.Equal(HttpStatusCode.OK, (await bob.GetAsync("/api/wallet/me")).StatusCode);       // another user
        Assert.Equal(HttpStatusCode.Created, (await Deposit(alice, "a1")).StatusCode);            // another budget
    }

    [Fact]
    public async Task Anonymous_floods_are_throttled_before_authorization()
    {
        await using var app = await TestApp.CreateAsync(settings: LowLimits);
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Deposit(client, $"k{i}")).StatusCode);

        AssertThrottled(await Deposit(client, "k5"));
    }

    [Fact]
    public async Task Login_attempts_are_limited_to_10_per_minute()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        await AuthTestHelper.RefreshCsrfAsync(client);

        async Task<HttpStatusCode> Attempt()
        {
            using var response = await client.PostAsJsonAsync("/api/auth/login",
                new { email = "nobody@example.com", password = "WrongPassword1!" });
            return response.StatusCode;
        }

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await Attempt());

        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt());
    }

    [Fact]
    public async Task Pre_login_endpoints_are_limited_to_10_per_minute()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        async Task<HttpStatusCode> Attempt()
        {
            using var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("/api/auth/register", content);
            return response.StatusCode;
        }

        for (var i = 0; i < 10; i++)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, await Attempt());

        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt());
    }
}