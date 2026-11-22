using SmartWallet.Application.Abstractions.Services;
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
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender, FakeEmailSender>();
            services.RemoveAll<DbContextOptions<SmartWalletContext>>();
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
            services.AddDbContext<SmartWalletContext>(o => o.UseSqlite(connection));
        }));
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            await context.Database.EnsureCreatedAsync();
            await TestSeed.AddDefaultsAsync(context);
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var request = new RegisterRequestDto { FirstName = "Jane", LastName = "Doe", Email = "jane@example.com", PhoneNumber = "01234567890", Password = "Password1!", ConfirmPassword = "Password1!" };
        request.Email = "test@gmail";
        var invalidEmail = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.BadRequest, invalidEmail.StatusCode);
        request.Email = "jane@example.com";
        request.PhoneNumber = "1234567890";
        var invalidPhone = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.BadRequest, invalidPhone.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            Assert.Equal(0, await db.Users.CountAsync());
        }
        request.PhoneNumber = "01234567890";
        var first = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SmartWalletContext>();
            var user = await db.Users.SingleAsync();
            Assert.NotEqual(request.Password, user.PasswordHash);
            Assert.True(user.IsActive);
            var wallet = await db.Wallet.SingleAsync();
            Assert.Equal(user.Id, wallet.UserId);
            Assert.Equal(0m, wallet.AvailableBalance);
            Assert.Equal(SmartWallet.Domain.Enums.WalletStatus.Active, wallet.Status);
            Assert.Equal("EGP", (await db.Currency.SingleAsync(x => x.Id == wallet.CurrencyId)).Code);
            var role = await (from membership in db.UserRoles join r in db.Roles on membership.RoleId equals r.Id
                              where membership.UserId == user.Id select r.Name).SingleAsync();
            Assert.Equal("User", role);
        }
        request.Email = "JANE@example.com";
        var duplicate = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        request.Email = "other@example.com"; request.Password = "x"; request.ConfirmPassword = "x";
        var weak = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }
}








