using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

/// <summary>
/// A throw-away SQL Server database per test (unique name), created with EnsureCreated and dropped on dispose.
/// Override the server with env var SMARTWALLET_TEST_SQL (a connection string WITHOUT a database name).
/// </summary>
public sealed class SqlServerTestDb : IAsyncDisposable
{
    private const string DefaultServer = @"Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True";

    private SqlServerTestDb() { }

    public string ConnectionString { get; private set; } = null!;
    public DbContextOptions<SmartWalletContext> Options { get; private set; } = null!;

    public static async Task<SqlServerTestDb> CreateAsync(bool seedDefaults = true)
    {
        var db = new SqlServerTestDb();
        var server = Environment.GetEnvironmentVariable("SMARTWALLET_TEST_SQL") ?? DefaultServer;
        db.ConnectionString = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = $"SmartWallet_Test_{Guid.NewGuid():N}"
        }.ConnectionString;
        db.Options = new DbContextOptionsBuilder<SmartWalletContext>().UseSqlServer(db.ConnectionString).Options;

        await using var context = db.CreateContext();
        await context.Database.EnsureCreatedAsync();
        if (seedDefaults)
            await TestSeed.AddDefaultsAsync(context);
        return db;
    }

    public SmartWalletContext CreateContext() => new(Options);

    public async ValueTask DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }
}
