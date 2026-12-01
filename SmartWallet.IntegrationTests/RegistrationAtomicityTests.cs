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

        // The trigger really fired, once, at the wallet insert, while the user row already existed in the same
        // transaction (the wallet has a foreign key to it). The assertions above show it is all gone afterwards.
        var firing = trigger.AssertFiredExactlyOnce();
        Assert.Equal(1, firing.Count("users"));
        Assert.Equal(0, firing.Count("wallets"));

        await trigger.DropAsync();
    }
}