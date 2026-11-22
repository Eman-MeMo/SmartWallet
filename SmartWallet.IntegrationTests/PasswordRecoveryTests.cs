using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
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

public class PasswordRecoveryTests
{
    [Fact]
    public async Task Reset_and_logout_revoke_existing_tokens_and_reset_token_is_single_use()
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
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            await db.Database.EnsureCreatedAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = new AppUser { Id = Guid.NewGuid(), FirstName = "Jane", LastName = "Doe", UserName = "jane@example.com",
                Email = "jane@example.com", EmailConfirmed = true, IsActive = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            Assert.True((await users.CreateAsync(user, "Password1!")).Succeeded);
            await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        var login = new LoginRequestDto { Email = "jane@example.com", Password = "Password1!" };
        var signedIn = await client.PostAsJsonAsync("/api/auth/login", login);
        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
        var oldCookie = signedIn.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("smartwallet_access=")).Split(';')[0];

        var sender = (FakeEmailSender)factory.Services.GetRequiredService<IEmailSender>();
        var unknown = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequestDto { Email = "unknown@example.com" });
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Null(sender.LastMessage);
        var forgot = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequestDto { Email = login.Email });
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        var token = Regex.Match(sender.LastMessage!, @"token in Smart Wallet: ([A-Za-z0-9_-]+)").Groups[1].Value;
        Assert.NotEmpty(token);
        var reset = new ResetPasswordRequestDto { Email = login.Email, Token = token, NewPassword = "NewPassword2!", ConfirmPassword = "NewPassword2!" };
        var invalid = new ResetPasswordRequestDto { Email = login.Email, Token = token + "broken", NewPassword = reset.NewPassword, ConfirmPassword = reset.NewPassword };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/reset-password", invalid)).StatusCode);
        var weak = new ResetPasswordRequestDto { Email = login.Email, Token = token, NewPassword = "weak", ConfirmPassword = "weak" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/reset-password", weak)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        using var replay = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        replay.DefaultRequestHeaders.Add("Cookie", oldCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.GetAsync("/api/auth/me")).StatusCode);

        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
        login.Password = reset.NewPassword;
        var newLogin = await client.PostAsJsonAsync("/api/auth/login", login);
        Assert.Equal(HttpStatusCode.NoContent, newLogin.StatusCode);
        var newCookie = newLogin.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("smartwallet_access=")).Split(';')[0];
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        var logoutCsrf = client.DefaultRequestHeaders.GetValues("X-CSRF-TOKEN").Single();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", logoutCsrf);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        replay.DefaultRequestHeaders.Remove("Cookie");
        replay.DefaultRequestHeaders.Add("Cookie", newCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.GetAsync("/api/auth/me")).StatusCode);
    }
}

