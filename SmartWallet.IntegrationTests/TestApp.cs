using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SmartWallet.API;
using SmartWallet.Application.Abstractions;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

/// <summary>The real API hosted in-process on top of its own throw-away SQL Server database.</summary>
public sealed class TestApp : IAsyncDisposable
{
    private TestApp(SqlServerTestDb db, WebApplicationFactory<Program> factory, CapturingLoggerProvider logs)
    {
        Db = db;
        Factory = factory;
        Logs = logs;
    }

    public SqlServerTestDb Db { get; }
    public WebApplicationFactory<Program> Factory { get; }

    /// <summary>Warnings and errors logged by the hosted app (including the exceptions behind a 500).</summary>
    public CapturingLoggerProvider Logs { get; }

    /// <param name="allowDatabaseTriggers">
    /// Set to true in tests that create triggers to inject failures (see <see cref="TriggerFriendlyContext"/>).
    /// </param>
    /// <param name="settings">Extra configuration for this app, e.g. "RateLimiting:MoneyPerMinute".</param>
    public static async Task<TestApp> CreateAsync(
        bool seedDefaults = true,
        bool allowDatabaseTriggers = false,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        var db = await SqlServerTestDb.CreateAsync(seedDefaults);
        var logs = new CapturingLoggerProvider();
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Jwt:Key", "integration-test-only-very-long-secret-key-123456789");
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                builder.UseSetting(key, value);

            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(logs);

                services.RemoveAll<DbContextOptions<SmartWalletContext>>();
                services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<SmartWalletContext>>();
                services.RemoveAll<SmartWalletContext>(); // drop the registration made by Program.cs

                if (allowDatabaseTriggers)
                {
                    var options = new DbContextOptionsBuilder<SmartWalletContext>().UseSqlServer(db.ConnectionString).Options;
                    services.AddSingleton(options);
                    services.AddScoped<SmartWalletContext, TriggerFriendlyContext>();
                }
                else
                {
                    services.AddDbContext<SmartWalletContext>(o => o.UseSqlServer(db.ConnectionString));
                }

                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender, FakeEmailSender>();
            });
        });
        return new TestApp(db, factory, logs);
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Db.DisposeAsync();
    }
}