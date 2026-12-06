using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class TokenValidationTests
{
    private const string Email = "a@example.com";

    private sealed class Env : IAsyncDisposable
    {
        public required TestApp App { get; init; }
        public required TokenForge Forge { get; init; }
        public required HttpClient LoggedIn { get; init; }
        public required Guid UserId { get; init; }
        public required string Stamp { get; init; }

        public async ValueTask DisposeAsync()
        {
            LoggedIn.Dispose();
            await App.DisposeAsync();
        }
    }

    /// <summary>One real, verified, logged-in user (with a wallet) whose token we can copy or break.</summary>
    private static async Task<Env> StartAsync()
    {
        var app = await TestApp.CreateAsync();
        var loggedIn = await AuthTestHelper.CreateLoggedInClientAsync(app, Email);
        await using var db = app.Db.CreateContext();
        var userId = (await db.Users.AsNoTracking().SingleAsync(u => u.Email == Email)).Id;
        var forge = new TokenForge(app);
        return new Env { App = app, Forge = forge, LoggedIn = loggedIn, UserId = userId, Stamp = await forge.StampAsync(userId) };
    }

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, string path = "/api/wallet/me")
    {
        using var response = await client.GetAsync(path);
        return response.StatusCode;
    }

    private static async Task SetActiveAsync(Env env, bool active)
    {
        await using var db = env.App.Db.CreateContext();
        (await db.Users.SingleAsync(u => u.Id == env.UserId)).IsActive = active;
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------ control: the forge builds tokens the API accepts

    [Fact]
    public async Task Correctly_built_tokens_are_accepted_so_the_rejections_below_mean_something()
    {
        await using var env = await StartAsync();

        using var real = env.Forge.ClientWithCookie(await env.Forge.ValidAsync(env.UserId));
        using var custom = env.Forge.ClientWithCookie(env.Forge.Custom(env.UserId, env.Stamp));

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(real));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(real, "/api/wallet/transactions"));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(custom));
    }

    // ------------------------------------------------------------ each broken token differs from a good one in ONE way

    private static readonly string[] RejectedKinds =
    [
        "tampered-signature", "tampered-payload", "wrong-key", "expired", "not-yet-valid", "wrong-issuer", "wrong-audience",
        "alg-none", "hs512-instead-of-hs256", "hs384-instead-of-hs256", "missing-stamp", "stale-stamp", "unknown-user",
        "subject-not-a-guid", "missing-subject", "garbage", "empty"
    ];

    public static IEnumerable<object[]> RejectedTokenKinds() => RejectedKinds.Select(kind => new object[] { kind });

    private static string Make(Env env, string kind)
    {
        var forge = env.Forge;
        var id = env.UserId;
        var stamp = env.Stamp;
        return kind switch
        {
            "tampered-signature" => TokenForge.TamperSignature(forge.Custom(id, stamp)),
            "tampered-payload" => TokenForge.TamperPayload(forge.Custom(id, stamp)),
            "wrong-key" => forge.Custom(id, stamp, key: "a-completely-different-signing-key-0123456789"),
            "expired" => forge.Custom(id, stamp, notBefore: DateTime.UtcNow.AddMinutes(-30), expires: DateTime.UtcNow.AddMinutes(-15)),
            "not-yet-valid" => forge.Custom(id, stamp, notBefore: DateTime.UtcNow.AddMinutes(10), expires: DateTime.UtcNow.AddMinutes(25)),
            "wrong-issuer" => forge.Custom(id, stamp, issuer: "someone-else"),
            "wrong-audience" => forge.Custom(id, stamp, audience: "someone-else"),
            "alg-none" => forge.AlgNone(id, stamp),
            "hs512-instead-of-hs256" => forge.Hs512(id, stamp),
            "hs384-instead-of-hs256" => forge.Custom(id, stamp, algorithm: Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha384),
            "missing-stamp" => forge.Custom(id, null),
            "stale-stamp" => forge.Custom(id, "stale-" + stamp),
            "unknown-user" => forge.Custom(Guid.NewGuid(), stamp),
            "subject-not-a-guid" => forge.Custom(null, stamp, subject: "not-a-guid"),
            "missing-subject" => forge.Custom(null, stamp),
            "garbage" => "not.a.jwt",
            "empty" => "",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    [Theory]
    [MemberData(nameof(RejectedTokenKinds))]
    public async Task A_broken_token_is_rejected_with_401(string kind)
    {
        await using var env = await StartAsync();
        using var client = env.Forge.ClientWithCookie(Make(env, kind));

        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client));
    }

    // ------------------------------------------------------------ where the token may come from

    [Fact]
    public async Task A_valid_token_in_the_authorization_header_or_the_query_string_is_ignored()
    {
        await using var env = await StartAsync();
        var token = await env.Forge.ValidAsync(env.UserId);

        using var cookie = env.Forge.ClientWithCookie(token);
        using var bearer = env.Forge.ClientWithBearer(token);
        using var anonymous = env.Forge.ClientWithCookie(null);

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(cookie));                                          // control
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(bearer));                                // header
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(anonymous, $"/api/wallet/me?access_token={token}")); // query string
    }

    // ------------------------------------------------------------ account state

    [Fact]
    public async Task A_deactivated_users_token_stops_working_everywhere_and_works_again_when_reactivated()
    {
        await using var env = await StartAsync();
        using var client = env.Forge.ClientWithCookie(await env.Forge.ValidAsync(env.UserId));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client));

        await SetActiveAsync(env, active: false);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/api/wallet/transactions"));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(env.LoggedIn)); // the real logged-in session too

        await SetActiveAsync(env, active: true); // proves the 401s above were about IsActive, nothing else
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client));
    }

    [Fact]
    public async Task Logging_out_kills_every_earlier_token_on_the_wallet_endpoints()
    {
        await using var env = await StartAsync();
        var token = await env.Forge.ValidAsync(env.UserId);
        using var copy = env.Forge.ClientWithCookie(token);
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(copy));

        var logout = await env.LoggedIn.PostAsync("/api/auth/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(copy));          // the copied token
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(env.LoggedIn));  // the session's own cookie
    }

    // ------------------------------------------------------------ every protected wallet endpoint

    [Fact]
    public async Task Every_protected_wallet_endpoint_answers_401_to_no_token_and_to_a_tampered_token()
    {
        await using var env = await StartAsync();
        var tampered = TokenForge.TamperSignature(await env.Forge.ValidAsync(env.UserId));
        var calls = new (HttpMethod Method, string Path, string? Json)[]
        {
            (HttpMethod.Get, "/api/wallet/me", null),
            (HttpMethod.Get, "/api/wallet/transactions", null),
            (HttpMethod.Get, "/api/wallet/transactions/TXN-1", null),
            (HttpMethod.Post, "/api/wallet/deposit", Body(10m)),
            (HttpMethod.Post, "/api/wallet/withdraw", Body(10m)),
            (HttpMethod.Post, "/api/wallet/transfer", "{\"recipientEmail\":\"b@example.com\",\"amount\":10}")
        };

        foreach (var token in new string?[] { null, tampered })
        {
            using var client = env.Forge.ClientWithCookie(token);
            foreach (var (method, path, json) in calls)
            {
                using var request = new HttpRequestMessage(method, path);
                if (json is not null)
                {
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    request.Headers.Add("Idempotency-Key", "k1");
                }

                using var response = await client.SendAsync(request);
                Assert.True(response.StatusCode == HttpStatusCode.Unauthorized,
                    $"{method} {path} with {(token is null ? "no token" : "a tampered token")} returned {(int)response.StatusCode}.");
            }
        }

        Assert.Equal((0m, 0, 0), await SnapshotAsync(env.App, Email)); // nothing was executed
    }
}