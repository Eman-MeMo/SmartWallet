using System.Net;
using System.Net.Http.Json;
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
public class RegistrationTests
{
    [Fact]
    public async Task Registration_hashes_password_and_rejects_duplicate_email()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseSetting("Jwt:Key", "integration-test-only-very-long-secret-key-123456789").ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<SmartWalletContext>>();
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
            services.AddDbContext<SmartWalletContext>(o => o.UseSqlite(connection));
        }));
        using (var scope = factory.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<SmartWalletContext>().Database.EnsureCreatedAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var request = new RegisterRequestDto { FirstName = "Jane", LastName = "Doe", Email = "jane@example.com", PhoneNumber = "01234567890", Password = "Password1!", ConfirmPassword = "Password1!" };
        var first = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            var user = await db.Users.SingleAsync();
            Assert.NotEqual(request.Password, user.PasswordHash);
            Assert.True(user.IsActive);
        }
        request.Email = "JANE@example.com";
        var duplicate = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        request.Email = "other@example.com"; request.Password = "x"; request.ConfirmPassword = "x";
        var weak = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }
}




