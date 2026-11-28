using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartWallet.API;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public class RegistrationAtomicityTests
{
    [Fact]
    public async Task Wallet_insert_failure_rolls_back_user_and_role()
    {
        await using var app = await TestApp.CreateAsync();
        var factory = app.Factory;
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER reject_wallet ON [Wallet] INSTEAD OF INSERT AS BEGIN THROW 50000, 'test failure', 1; END");
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var request = new RegisterRequestDto { FirstName = "Jane", LastName = "Doe", Email = "failure@example.com",
            PhoneNumber = "01234567890", Password = "Password1!", ConfirmPassword = "Password1!" };
        var response = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var verificationScope = factory.Services.CreateScope();
        var db = verificationScope.ServiceProvider.GetRequiredService<SmartWalletContext>();
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.UserRoles.CountAsync());
        Assert.Equal(0, await db.Wallet.CountAsync());
        Assert.Null(((FakeEmailSender)factory.Services.GetRequiredService<IEmailSender>()).LastMessage);
    }
}
