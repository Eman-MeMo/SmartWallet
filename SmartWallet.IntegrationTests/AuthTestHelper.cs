using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.DTOs.Auth;

namespace SmartWallet.IntegrationTests;

public static class AuthTestHelper
{
    /// <summary>Registers, verifies the email, logs in, and returns a client holding the auth cookie + a fresh CSRF header.</summary>
    public static async Task<HttpClient> CreateLoggedInClientAsync(
        TestApp app, string email, string phone = "01234567890", string password = "Password1!")
    {
        var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });

        var register = new RegisterRequestDto
        {
            FirstName = "Test",
            LastName = "User",
            Email = email,
            PhoneNumber = phone,
            Password = password,
            ConfirmPassword = password
        };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", register)).StatusCode);

        var sender = (FakeEmailSender)app.Factory.Services.GetRequiredService<IEmailSender>();
        var code = Regex.Match(sender.LastMessage!, @"\b\d{6}\b").Value;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/verify-email",
            new EmailVerificationRequestDto { Email = email, Code = code })).StatusCode);

        await RefreshCsrfAsync(client);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        // The antiforgery token is bound to the identity, so fetch a new one after logging in.
        await RefreshCsrfAsync(client);
        using var me = await client.GetAsync("/api/auth/me");
        me.EnsureSuccessStatusCode();
        var identity = JsonSerializer.Deserialize<JsonElement>(await me.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Add("X-Expected-User-Id", identity.GetProperty("userId").GetString());
        return client;
    }

    public static async Task RefreshCsrfAsync(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var response = await client.GetAsync("/api/auth/csrf");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode,
            $"GET /api/auth/csrf returned {(int)response.StatusCode}. Headers: {response.Headers} Body: {body}");

        var csrf = JsonSerializer.Deserialize<JsonElement>(body);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
    }
}
