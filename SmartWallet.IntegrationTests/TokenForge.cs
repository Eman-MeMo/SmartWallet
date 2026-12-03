using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using SmartWallet.API.Authentication;
using SmartWallet.Application.Abstractions.Services;
using System.Security.Cryptography;

namespace SmartWallet.IntegrationTests;

/// <summary>Builds access tokens: the real thing (via the app's own token service) and deliberately broken variants.</summary>
public sealed class TokenForge(TestApp app)
{
    private IConfiguration Configuration => app.Factory.Services.GetRequiredService<IConfiguration>();
    private string Key => Configuration["Jwt:Key"]!;
    private string Issuer => Configuration["Jwt:Issuer"]!;
    private string Audience => Configuration["Jwt:Audience"]!;

    /// <summary>The user's current security-stamp hash, which every valid token must carry.</summary>
    public async Task<string> StampAsync(Guid userId)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAccountSecurityService>()
                   .GetSecurityStampHashAsync(userId, CancellationToken.None)
               ?? throw new InvalidOperationException("The user has no security stamp.");
    }

    /// <summary>Exactly what login puts in the cookie, made by the app's own JwtTokenService.</summary>
    public async Task<string> ValidAsync(Guid userId)
    {
        var stamp = await StampAsync(userId);
        using var scope = app.Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<JwtTokenService>().CreateToken(userId, stamp);
    }

    /// <summary>A token that is valid unless one of the parameters breaks it.</summary>
    public string Custom(
        Guid? userId, string? stampHash,
        string? key = null, string? algorithm = null, string? issuer = null, string? audience = null,
        DateTime? notBefore = null, DateTime? expires = null, string? subject = null)
    {
        var claims = new List<Claim>();
        if (subject is not null || userId is not null)
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, subject ?? userId!.Value.ToString()));
        if (stampHash is not null)
            claims.Add(new Claim("security_stamp_hash", stampHash));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? Key)), algorithm ?? SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer ?? Issuer, audience ?? Audience, claims,
            notBefore ?? DateTime.UtcNow.AddMinutes(-1), expires ?? DateTime.UtcNow.AddMinutes(15), credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>An unsigned token ("alg": "none") with otherwise perfect claims.</summary>
    public string AlgNone(Guid userId, string stampHash)
    {
        static string Encode(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
        var expires = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds();
        var header = Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}");
        var payload = Encode(
            $"{{\"sub\":\"{userId}\",\"security_stamp_hash\":\"{stampHash}\",\"iss\":\"{Issuer}\",\"aud\":\"{Audience}\",\"exp\":{expires}}}");
        return $"{header}.{payload}.";
    }
    public string Hs512(Guid userId, string stampHash)
    {
        static string EncodeJson(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
        var expires = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds();
        var header = EncodeJson("{\"alg\":\"HS512\",\"typ\":\"JWT\"}");
        var payload = EncodeJson(
            $"{{\"sub\":\"{userId}\",\"security_stamp_hash\":\"{stampHash}\",\"iss\":\"{Issuer}\",\"aud\":\"{Audience}\",\"exp\":{expires}}}");
        var signature = HMACSHA512.HashData(Encoding.UTF8.GetBytes(Key), Encoding.UTF8.GetBytes($"{header}.{payload}"));
        return $"{header}.{payload}.{Base64UrlEncoder.Encode(signature)}";
    }
    // Flip a character in the middle of a segment: the last character of a base64url string can carry unused bits,
    // so changing it might not change the decoded bytes.
    public static string TamperSignature(string token) => Tamper(token, segment: 2);
    public static string TamperPayload(string token) => Tamper(token, segment: 1);

    private static string Tamper(string token, int segment)
    {
        var parts = token.Split('.');
        var chars = parts[segment].ToCharArray();
        chars[10] = chars[10] == 'A' ? 'B' : 'A';
        parts[segment] = new string(chars);
        return string.Join('.', parts);
    }

    /// <summary>A client that sends the token the way the browser would: in the smartwallet_access cookie.</summary>
    public HttpClient ClientWithCookie(string? token)
    {
        var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        if (token is not null)
            client.DefaultRequestHeaders.Add("Cookie", $"smartwallet_access={token}");
        return client;
    }

    /// <summary>A client that sends the token in the Authorization header instead (the API must ignore it).</summary>
    public HttpClient ClientWithBearer(string token)
    {
        var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}