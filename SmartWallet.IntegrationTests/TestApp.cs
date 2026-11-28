using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartWallet.API;
using SmartWallet.Application.Abstractions;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

/// <summary>The real API hosted in-process on top of its own throw-away SQL Server database.</summary>
public sealed class TestApp : IAsyncDisposable
{
    private TestApp(SqlServerTestDb db, WebApplicationFactory<Program> factory)
    {
        Db = db;
        Factory = factory;
    }

    public SqlServerTestDb Db { get; }
    public WebApplicationFactory<Program> Factory { get; }

    public static async Task<TestApp> CreateAsync(bool seedDefaults = true)
    {
        var db = await SqlServerTestDb.CreateAsync(seedDefaults);
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Key", "integration-test-only-very-long-secret-key-123456789")
                .ConfigureServices(services =>
                {
                    services.RemoveAll<DbContextOptions<SmartWalletContext>>();
                    services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
                    services.AddDbContext<SmartWalletContext>(o => o.UseSqlServer(db.ConnectionString));
                    services.RemoveAll<IEmailSender>();
                    services.AddSingleton<IEmailSender, FakeEmailSender>();
                }));
        return new TestApp(db, factory);
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Db.DisposeAsync();
    }
}
