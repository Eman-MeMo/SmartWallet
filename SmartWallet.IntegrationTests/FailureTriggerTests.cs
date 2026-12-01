using System.Net;

namespace SmartWallet.IntegrationTests;

public class FailureTriggerTests
{
    [Fact]
    public async Task The_checker_fails_when_the_trigger_did_not_fire()
    {
        await using var app = await TestApp.CreateAsync(allowDatabaseTriggers: true);
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");
        var trigger = FailureTrigger.LedgerInsert(app);
        await trigger.InstallAsync();
        await trigger.DropAsync(); // removed before the request, so nothing can fail

        var response = await WalletApiTestHelper.PostAsync(
            client, "/api/wallet/deposit", WalletApiTestHelper.Body(10m), "k1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.ThrowsAny<Exception>(() => trigger.AssertFiredExactlyOnce()); // a trigger that never ran is detected
    }
}