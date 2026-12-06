using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class ExpectedUserEndpointTests
{
    [Theory]
    [InlineData("deposit")]
    [InlineData("withdraw")]
    [InlineData("transfer")]
    public async Task Account_switch_cannot_execute_or_replay_another_users_request(string operation)
    {
        await using var app = await TestApp.CreateAsync();
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, "alice@example.com");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, "bob@example.com", "01234567891");
        await SetBalanceAsync(app, "alice@example.com", 100m);
        await SetBalanceAsync(app, "bob@example.com", 100m);
        var aliceId = alice.DefaultRequestHeaders.GetValues("X-Expected-User-Id").Single();
        var bobId = bob.DefaultRequestHeaders.GetValues("X-Expected-User-Id").Single();
        var path = "/api/wallet/" + operation;
        var body = operation == "transfer" ? JsonSerializer.Serialize(new { recipientEmail = "bob@example.com", amount = 10m }) : Body(10m);
        const string key = "account-switch-test";

        var beforeAlice = await SnapshotAsync(app, "alice@example.com");
        var beforeBob = await SnapshotAsync(app, "bob@example.com");
        bob.DefaultRequestHeaders.Remove("X-Expected-User-Id");
        bob.DefaultRequestHeaders.Add("X-Expected-User-Id", aliceId);
        using (var mismatch = await PostAsync(bob, path, body, key)) Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(beforeAlice, await SnapshotAsync(app, "alice@example.com"));
        Assert.Equal(beforeBob, await SnapshotAsync(app, "bob@example.com"));

        using (var original = await PostAsync(alice, path, body, key)) Assert.Equal(HttpStatusCode.Created, original.StatusCode);
        var afterAlice = await SnapshotAsync(app, "alice@example.com");
        var afterBob = await SnapshotAsync(app, "bob@example.com");
        using (var mismatch = await PostAsync(bob, path, body, key)) Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(afterAlice, await SnapshotAsync(app, "alice@example.com"));
        Assert.Equal(afterBob, await SnapshotAsync(app, "bob@example.com"));
        using (var replay = await PostAsync(alice, path, body, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        }
        Assert.Equal(afterAlice, await SnapshotAsync(app, "alice@example.com"));
        Assert.Equal(afterBob, await SnapshotAsync(app, "bob@example.com"));
        Assert.NotEqual(aliceId, bobId);
    }

    [Theory]
    [InlineData("deposit")]
    [InlineData("withdraw")]
    [InlineData("transfer")]
    public async Task Missing_or_invalid_expected_identity_is_rejected_without_changes(string operation)
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "alice@example.com");
        await SetBalanceAsync(app, "alice@example.com", 100m);
        var before = await SnapshotAsync(app, "alice@example.com");
        var body = operation == "transfer" ? JsonSerializer.Serialize(new { recipientEmail = "bob@example.com", amount = 10m }) : Body(10m);
        client.DefaultRequestHeaders.Remove("X-Expected-User-Id");
        using (var missing = await PostAsync(client, "/api/wallet/" + operation, body, "missing-id")) Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        client.DefaultRequestHeaders.Add("X-Expected-User-Id", "invalid");
        using (var invalid = await PostAsync(client, "/api/wallet/" + operation, body, "invalid-id")) Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(before, await SnapshotAsync(app, "alice@example.com"));
    }
}
