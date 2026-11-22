using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartWallet.API;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public class EmailVerificationTests
{
    [Fact]
    public async Task Attempts_are_limited_and_expired_codes_are_rejected()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Key", "integration-test-only-very-long-secret-key-123456789")
                .ConfigureServices(services =>
                {
                    services.RemoveAll<DbContextOptions<SmartWalletContext>>();
                    services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
                    services.AddDbContext<SmartWalletContext>(o => o.UseSqlite(connection));
                    services.RemoveAll<IEmailSender>();
                    services.AddSingleton<IEmailSender, FakeEmailSender>();
                }));
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            await context.Database.EnsureCreatedAsync();
            await TestSeed.AddDefaultsAsync(context);
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var request = new RegisterRequestDto { FirstName = "Test", LastName = "User", Email = "user@example.com",
            PhoneNumber = "01234567890", Password = "Password1!", ConfirmPassword = "Password1!" };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", request)).StatusCode);
        var sender = (FakeEmailSender)factory.Services.GetRequiredService<IEmailSender>();
        var code = Regex.Match(sender.LastMessage!, @"\b\d{6}\b").Value;
        Assert.Equal(6, code.Length);
        Assert.Contains("Confirm your email", sender.LastHtml);
        Assert.Contains(code, sender.LastHtml);
        Assert.Contains("10 minutes", sender.LastHtml);
        var wrong = code == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/verify-email",
                new EmailVerificationRequestDto { Email = request.Email, Code = wrong })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/verify-email",
            new EmailVerificationRequestDto { Email = request.Email, Code = code })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            var challenge = await db.Set<EmailVerification>().SingleAsync();
            Assert.Equal(5, challenge.FailedAttempts);
            challenge.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
            challenge.FailedAttempts = 0;
            challenge.LastSentAt = DateTime.UtcNow.AddMinutes(-2);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/verify-email",
            new EmailVerificationRequestDto { Email = request.Email, Code = code })).StatusCode);
        var resend = await client.PostAsJsonAsync("/api/auth/resend-email-verification",
            new ResendVerificationRequestDto { Email = request.Email });
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        var newCode = Regex.Match(sender.LastMessage!, @"\b\d{6}\b").Value;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/verify-email",
            new EmailVerificationRequestDto { Email = request.Email, Code = newCode })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            Assert.True((await db.Users.SingleAsync()).EmailConfirmed);
            Assert.Equal(0, await db.Set<EmailVerification>().CountAsync());
        }
    }
}



