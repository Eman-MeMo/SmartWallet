using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public class RegistrationAtomicityTests
{
    [Fact]
    public async Task Wallet_insert_failure_rolls_back_user_and_role()
    {
        await using var app = await TestApp.CreateAsync(allowDatabaseTriggers: true);
        var factory = app.Factory;

        var trigger = FailureTrigger.WalletInsert(app);
        await trigger.InstallAsync();

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var request = new RegisterRequestDto
        {
            FirstName = "Jane",
            LastName = "Doe",
            Email = "failure@example.com",
            PhoneNumber = "01234567890",
            Password = "Password1!",
            ConfirmPassword = "Password1!"
        };
        var response = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var verificationScope = factory.Services.CreateScope();
        var db = verificationScope.ServiceProvider.GetRequiredService<SmartWalletContext>();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.UserRoles.CountAsync());
        Assert.Equal(0, await db.Wallet.CountAsync());
        Assert.Null(((FakeEmailSender)factory.Services.GetRequiredService<IEmailSender>()).LastMessage);

        // The trigger fired exactly once, at the wallet insert (checked inside AssertFiredExactlyOnce).
        var firing = trigger.AssertFiredExactlyOnce();

        // At that moment the user row was already visible inside the open transaction...
        Assert.Equal(1, firing.Count("users"));
        // ...and the wallet was not there yet (INSTEAD OF: its insert never happened).
        Assert.Equal(0, firing.Count("walletCount"));
        Assert.Empty(firing.WalletBalances);

        // The assertions above (nothing left afterwards) show the user was uncommitted: it was inside that transaction
        // and the rollback removed it.
        await trigger.DropAsync();
    }
}