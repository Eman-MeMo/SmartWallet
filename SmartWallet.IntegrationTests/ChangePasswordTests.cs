using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

public class ChangePasswordTests
{
    [Fact]
    public async Task Change_requires_authentication_csrf_current_password_and_revokes_old_sessions()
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
            var user = new AppUser { Id = Guid.NewGuid(), FirstName = "Jane", LastName = "Doe",
                UserName = "jane@example.com", Email = "jane@example.com", EmailConfirmed = true, IsActive = true,
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            Assert.True((await users.CreateAsync(user, "Password1!")).Succeeded);
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var change = new ChangePasswordRequestDto { CurrentPassword = "Password1!", NewPassword = "NewPassword2!", ConfirmPassword = "NewPassword2!" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/change-password", change)).StatusCode);
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        var login = new LoginRequestDto { Email = "jane@example.com", Password = "Password1!" };
        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", login);
        Assert.Equal(HttpStatusCode.NoContent, loginResponse.StatusCode);
        var oldCookie = loginResponse.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("smartwallet_access=")).Split(';')[0];
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        var authenticatedCsrf = csrf.GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/change-password", change)).StatusCode);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", authenticatedCsrf);
        change.CurrentPassword = "wrong";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/change-password", change)).StatusCode);
        change.CurrentPassword = "Password1!";
        change.ConfirmPassword = "different";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/change-password", change)).StatusCode);
        change.NewPassword = "weak"; change.ConfirmPassword = "weak";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/change-password", change)).StatusCode);
        change.NewPassword = "NewPassword2!"; change.ConfirmPassword = "NewPassword2!";
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/change-password", change)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        using var replay = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        replay.DefaultRequestHeaders.Add("Cookie", oldCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.GetAsync("/api/auth/me")).StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
        login.Password = "NewPassword2!";
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
    }
}
