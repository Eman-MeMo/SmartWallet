using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Enums;

namespace SmartWallet.IntegrationTests;

public class WalletEndpointTests
{
    [Fact]
    public async Task Get_wallet_requires_authentication()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/wallet/me")).StatusCode);
    }

    [Fact]
    public async Task Registration_creates_an_empty_active_EGP_wallet_visible_through_the_endpoint()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        var response = await client.GetAsync("/api/wallet/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0m, json.GetProperty("availableBalance").GetDecimal());
        Assert.Equal("EGP", json.GetProperty("currencyCode").GetString());
        Assert.Equal("Active", json.GetProperty("status").GetString());

        // No ids leak out of the API.
        var properties = json.EnumerateObject().Select(p => p.Name).Order().ToArray();
        Assert.Equal(new[] { "availableBalance", "currencyCode", "status", "updatedAt" }, properties);
    }

    [Fact]
    public async Task Each_user_only_ever_sees_their_own_wallet()
    {
        await using var app = await TestApp.CreateAsync();
        using var clientA = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com", "01234567890");
        using var clientB = await AuthTestHelper.CreateLoggedInClientAsync(app, "b@example.com", "01234567891");

        await using (var db = app.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync(w => w.User.Email == "a@example.com")).AvailableBalance = 150.25m;
            (await db.Wallet.SingleAsync(w => w.User.Email == "b@example.com")).AvailableBalance = 7m;
            await db.SaveChangesAsync();
            var walletBId = (await db.Wallet.SingleAsync(w => w.User.Email == "b@example.com")).Id;
            var userBId = (await db.Users.SingleAsync(u => u.Email == "b@example.com")).Id;

            // A cannot reach B's wallet by id, and extra query values are ignored.
            Assert.Equal(HttpStatusCode.NotFound, (await clientA.GetAsync($"/api/wallet/{walletBId}")).StatusCode);
            var spoofed = await clientA.GetFromJsonAsync<JsonElement>($"/api/wallet/me?userId={userBId}&walletId={walletBId}");
            Assert.Equal(150.25m, spoofed.GetProperty("availableBalance").GetDecimal());
        }

        var a = await clientA.GetFromJsonAsync<JsonElement>("/api/wallet/me");
        var b = await clientB.GetFromJsonAsync<JsonElement>("/api/wallet/me");
        Assert.Equal(150.25m, a.GetProperty("availableBalance").GetDecimal());
        Assert.Equal(7m, b.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task Frozen_wallet_balance_is_still_readable()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        await using (var db = app.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync()).Status = WalletStatus.Frozen;
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/wallet/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Frozen", json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task User_without_a_wallet_gets_404()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, "a@example.com");

        await using (var db = app.Db.CreateContext())
        {
            db.Wallet.Remove(await db.Wallet.SingleAsync());
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/wallet/me")).StatusCode);
    }
}