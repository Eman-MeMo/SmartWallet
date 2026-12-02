using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Domain.Enums;
using SmartWallet.Infrastructure.Data;
using SmartWallet.Infrastructure.Repositories;
using System.Collections.Concurrent;
using System.Data.Common;

namespace SmartWallet.IntegrationTests;

public class TransactionHistoryQueryTests
{
    private static readonly DateTime Base = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Commands.Enqueue(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Enqueue(command.CommandText);
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }
    }

    /// <summary>Alice has 30 deposits (one per minute, TXN-Q-000..029); Bob has 10 more that must never match Alice's wallet.</summary>
    private static async Task<int> SeedAsync(SqlServerTestDb db)
    {
        await using var setup = db.CreateContext();
        var (alice, aliceWallet) = await WalletTestData.AddUserWithWalletAsync(setup, "a@example.com");
        var (bob, bobWallet) = await WalletTestData.AddUserWithWalletAsync(setup, "b@example.com");

        for (var i = 0; i < 30; i++)
        {
            var transaction = WalletTestData.NewDeposit(alice.Id, aliceWallet, $"a-{i}", $"TXN-Q-{i:D3}", 10m + i);
            transaction.CreatedAt = Base.AddMinutes(i);
            setup.Transaction.Add(transaction);
        }
        for (var i = 0; i < 10; i++)
        {
            var transaction = WalletTestData.NewDeposit(bob.Id, bobWallet, $"b-{i}", $"TXN-B-{i:D3}");
            transaction.CreatedAt = Base.AddMinutes(i);
            setup.Transaction.Add(transaction);
        }
        await setup.SaveChangesAsync();
        return aliceWallet.Id;
    }

    private static SmartWalletContext RecordingContext(SqlServerTestDb db, CommandRecorder recorder)
        => new(new DbContextOptionsBuilder<SmartWalletContext>()
            .UseSqlServer(db.ConnectionString)
            .AddInterceptors(recorder)
            .Options);

    [Fact]
    public async Task History_filters_orders_and_pages_in_sql_and_never_tracks_entities()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var aliceWalletId = await SeedAsync(db);
        var recorder = new CommandRecorder();
        await using var context = RecordingContext(db, recorder);

        // Alice's deposits in [minute 5, minute 35): minutes 5..29 = 25 rows. Page 2 of size 5 = minutes 24..20.
        var filter = new TransactionFilter(TransactionType.Deposit, null, Base.AddMinutes(5), Base.AddMinutes(35));
        var result = await new TransactionRepository(context).GetHistoryAsync(aliceWalletId, filter, page: 2, pageSize: 5);

        // The right rows: only this wallet's, in order, and only one page of them were materialized.
        Assert.Equal(25, result.TotalCount);
        Assert.Equal(
            new[] { "TXN-Q-024", "TXN-Q-023", "TXN-Q-022", "TXN-Q-021", "TXN-Q-020" },
            result.Rows.Select(r => r.ReferenceNumber));

        // Read-only: nothing was tracked.
        Assert.Empty(context.ChangeTracker.Entries());

        // Exactly two statements ran: a COUNT and the page. There is no "load everything, filter in C#" query.
        var commands = recorder.Commands.ToArray();
        Assert.Equal(2, commands.Length);

        var count = commands[0];
        Assert.Contains("COUNT(*)", count);
        Assert.Contains("WHERE", count);
        Assert.Contains("SourceWalletId", count);
        Assert.Contains("DestinationWalletId", count);
        Assert.Contains("[Type]", count);                // the type filter is part of the SQL
        Assert.Contains("[CreatedAt] >=", count);        // from (inclusive)
        Assert.Contains("[CreatedAt] <", count);         // to (exclusive)

        var pageQuery = commands[1];
        Assert.Contains("WHERE", pageQuery);
        Assert.Contains("[Type]", pageQuery);
        Assert.Contains("ORDER BY", pageQuery);
        Assert.Contains("[CreatedAt] DESC", pageQuery);
        Assert.Contains("[Id] DESC", pageQuery);          // tie-breaker
        Assert.Contains("OFFSET", pageQuery);
        Assert.Contains("FETCH NEXT", pageQuery);
    }

    [Fact]
    public async Task Details_are_a_single_filtered_query_that_never_tracks_entities()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var aliceWalletId = await SeedAsync(db);
        var recorder = new CommandRecorder();
        await using var context = RecordingContext(db, recorder);
        var repository = new TransactionRepository(context);

        var row = await repository.GetForWalletAsync(aliceWalletId, "TXN-Q-007");

        Assert.NotNull(row);
        Assert.Equal(17m, row!.Amount);
        Assert.Empty(context.ChangeTracker.Entries());

        var sql = Assert.Single(recorder.Commands);
        Assert.Contains("WHERE", sql);
        Assert.Contains("[ReferenceNumber]", sql);
        Assert.Contains("TOP(1)", sql);

        // Bob's reference is invisible through Alice's wallet.
        Assert.Null(await repository.GetForWalletAsync(aliceWalletId, "TXN-B-003"));
    }
}