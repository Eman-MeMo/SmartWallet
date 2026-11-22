using SmartWallet.Application.Abstractions.Services;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartWallet.API;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public class LoginTests
{
    [Fact]
    public async Task Login_requires_csrf_and_returns_secure_cookie_for_valid_credentials()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Key", "integration-test-only-very-long-secret-key-123456789")
                .ConfigureServices(services =>
                {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender, FakeEmailSender>();
                    services.RemoveAll<DbContextOptions<SmartWalletContext>>();
                    services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
                    services.AddDbContext<SmartWalletContext>(options => options.UseSqlite(connection));
                }));
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            await context.Database.EnsureCreatedAsync();
            await TestSeed.AddDefaultsAsync(context);
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        var register = new RegisterRequestDto { FirstName = "Jane", LastName = "Doe", Email = "jane@example.com", PhoneNumber = "01234567890", Password = "Password1!", ConfirmPassword = "Password1!" };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", register)).StatusCode);

        var sender = (FakeEmailSender)factory.Services.GetRequiredService<IEmailSender>();
        var match = System.Text.RegularExpressions.Regex.Match(sender.LastMessage!, @"\b\d{6}\b");
        Assert.True(match.Success);
        var wrongCode = match.Value == "000000" ? "000001" : "000000";
        var wrong = await client.PostAsJsonAsync("/api/auth/verify-email", new EmailVerificationRequestDto { Email = register.Email, Code = wrongCode });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var verify = await client.PostAsJsonAsync("/api/auth/verify-email", new EmailVerificationRequestDto { Email = register.Email, Code = match.Value });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/verify-email",
            new EmailVerificationRequestDto { Email = register.Email, Code = match.Value })).StatusCode);
        var login = new LoginRequestDto { Email = register.Email, Password = register.Password };
        var noCsrf = await client.PostAsJsonAsync("/api/auth/login", login); Assert.True(noCsrf.StatusCode == HttpStatusCode.BadRequest, await noCsrf.Content.ReadAsStringAsync());
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        login.Password = "wrong";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
        login.Password = register.Password;
        var response = await client.PostAsJsonAsync("/api/auth/login", login);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("smartwallet_access="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            var user = await db.Users.SingleAsync();
            user.IsActive = false;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var authenticatedCsrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", authenticatedCsrf.GetProperty("token").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);
    }
}








