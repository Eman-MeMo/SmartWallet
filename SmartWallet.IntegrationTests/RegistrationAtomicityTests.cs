using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartWallet.API;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public class RegistrationAtomicityTests
{
    [Fact]
    public async Task Wallet_insert_failure_rolls_back_user_and_role()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Key", "integration-test-only-very-long-secret-key-123456789")
                .ConfigureServices(services =>
                {
                    services.RemoveAll<DbContextOptions<SmartWalletContext>>();
                    services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
                    services.AddDbContext<SmartWalletContext>(options => options.UseSqlite(connection));
                    services.RemoveAll<IEmailSender>();
                    services.AddSingleton<IEmailSender, FakeEmailSender>();
                }));
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            await context.Database.EnsureCreatedAsync();
            await TestSeed.AddDefaultsAsync(context);
            await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER reject_wallet BEFORE INSERT ON Wallet BEGIN SELECT RAISE(ABORT, 'test failure'); END;");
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
