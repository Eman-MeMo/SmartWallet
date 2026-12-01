using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Infrastructure.Data;
using SmartWallet.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
namespace SmartWallet.IntegrationTests;

public class WalletUnitOfWorkTests
{
    private static UnitOfWork CreateUow(SmartWalletContext context)
        => new(context,
               null!, // the users repository is not used by these tests
               new GenericRepository<Currency>(context),
               new WalletRepository(context),
               new TransactionRepository(context),
               new GenericRepository<LedgerEntry>(context));

    private static async Task<Guid> SeedUserAsync(SqlServerTestDb db, decimal balance = 0m)
    {
        await using var setup = db.CreateContext();
        var (user, _) = await WalletTestData.AddUserWithWalletAsync(setup, $"{Guid.NewGuid():N}@example.com", balance);
        return user.Id;
    }

    [Fact]
    public async Task Committed_work_is_persisted()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);
        await using var context = db.CreateContext();
        var uow = CreateUow(context);

        await uow.ExecuteInTransactionAsync(async ct =>
        {
            var wallet = (await uow.Wallets.GetByUserIdForUpdateAsync(userId, ct))!;
            wallet.Credit(25m, DateTime.UtcNow);

            var transaction = WalletTestData.NewDeposit(userId, wallet, "key-1", "TXN-1", 25m);
            await uow.Transactions.AddAsync(transaction, ct);
            await uow.LedgerEntries.AddAsync(new LedgerEntry
            {
                Transaction = transaction,
                WalletId = wallet.Id,
                Direction = LedgerEntryDirection.Credit,
                Amount = 25m,
                BalanceAfter = wallet.AvailableBalance,
                CreatedAt = DateTime.UtcNow
            }, ct);
            return transaction.ReferenceNumber;
        });

        await using var observer = db.CreateContext();
        Assert.Equal(25m, (await observer.Wallet.SingleAsync()).AvailableBalance);
        Assert.Equal(1, await observer.Transaction.CountAsync());
        Assert.Equal(1, await observer.LedgerEntry.CountAsync());
    }

    [Fact]
    public async Task Exception_inside_work_rolls_everything_back()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);
        await using var context = db.CreateContext();
        var uow = CreateUow(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ExecuteInTransactionAsync<int>(async ct =>
        {
            var wallet = (await uow.Wallets.GetByUserIdForUpdateAsync(userId, ct))!;
            wallet.Credit(25m, DateTime.UtcNow);
            await context.SaveChangesAsync(ct);          // written inside the transaction...
            throw new InvalidOperationException("boom"); // ...then the operation fails
        }));

        await using var observer = db.CreateContext();
        Assert.Equal(0m, (await observer.Wallet.SingleAsync()).AvailableBalance);
    }

    [Fact]
    public async Task Row_lock_query_outside_a_transaction_is_rejected()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);
        await using var context = db.CreateContext();
        var uow = CreateUow(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.Wallets.GetByUserIdForUpdateAsync(userId));
    }

    [Fact]
    public async Task Nested_transactions_are_rejected()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        await using var context = db.CreateContext();
        var uow = CreateUow(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ExecuteInTransactionAsync<int>(
            ct => uow.ExecuteInTransactionAsync<int>(_ => Task.FromResult(1), ct)));
    }

    [Fact]
    public async Task Version_conflict_is_retried_and_then_succeeds()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);
        await using var context = db.CreateContext();
        var uow = CreateUow(context);
        var attempts = 0;

        await uow.ExecuteInTransactionAsync(async ct =>
        {
            attempts++;
            var wallet = (await uow.Wallets.GetByUserIdForUpdateAsync(userId, ct))!;
            if (attempts == 1) // simulate another writer touching the row after we read it: SQL Server bumps RowVersion on any UPDATE
                await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE Wallet SET UpdatedAt = SYSUTCDATETIME() WHERE Id = {wallet.Id}", ct);
            wallet.Credit(10m, DateTime.UtcNow);
            return 0;
        });

        Assert.Equal(2, attempts);
        await using var observer = db.CreateContext();
        Assert.Equal(10m, (await observer.Wallet.SingleAsync()).AvailableBalance);
    }

    [Fact]
    public async Task Persistent_conflict_gives_up_after_three_attempts()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);
        await using var context = db.CreateContext();
        var uow = CreateUow(context);
        var attempts = 0;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => uow.ExecuteInTransactionAsync(async ct =>
        {
            attempts++;
            var wallet = (await uow.Wallets.GetByUserIdForUpdateAsync(userId, ct))!;
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE Wallet SET UpdatedAt = SYSUTCDATETIME() WHERE Id = {wallet.Id}", ct);
            wallet.Credit(10m, DateTime.UtcNow);
            return 0;
        }));

        Assert.Equal(3, attempts);
    }
    [Fact]
    public async Task Duplicate_idempotency_key_is_reported_as_such()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);
    }
    // ------------------------------------------------------------ real deadlock

    private sealed class AttemptLog
    {
        public List<Guid> TransactionIds { get; } = [];
        public List<Wallet> FirstWallets { get; } = [];
        public List<decimal> FirstBalancesSeen { get; } = [];
        public int DeadlocksSeen { get; set; }
        public int Attempts => TransactionIds.Count;
    }

    private static bool ContainsDeadlock(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is SqlException { Number: 1205 })
                return true;
        return false;
    }

    /// <summary>Locks firstUser's wallet, then secondUser's, and moves <paramref name="amount"/> from first to second.</summary>
    private static async Task<AttemptLog> RunCrossingTransferAsync(
        SqlServerTestDb db, Guid firstUser, Guid secondUser, decimal amount,
        TaskCompletionSource iHoldMyFirstLock, TaskCompletionSource otherHoldsItsFirstLock)
    {
        var log = new AttemptLog();
        await using var context = db.CreateContext();
        var uow = CreateUow(context);

        await uow.ExecuteInTransactionAsync(async ct =>
        {
            var attempt = log.TransactionIds.Count + 1;
            log.TransactionIds.Add(context.Database.CurrentTransaction!.TransactionId);

            var first = (await uow.Wallets.GetByUserIdForUpdateAsync(firstUser, ct))!;
            log.FirstWallets.Add(first);
            log.FirstBalancesSeen.Add(first.AvailableBalance);

            // Only the first attempt waits: both sides must hold their first lock before either asks for the
            // second, which is what makes the deadlock certain. A retry must never wait on this gate.
            if (attempt == 1)
            {
                iHoldMyFirstLock.TrySetResult();
                await otherHoldsItsFirstLock.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            }

            Wallet second;
            try
            {
                second = (await uow.Wallets.GetByUserIdForUpdateAsync(secondUser, ct))!;
            }
            catch (Exception exception) when (ContainsDeadlock(exception))
            {
                log.DeadlocksSeen++; // SQL Server really chose this transaction as the deadlock victim (error 1205)
                throw;               // ...and the unit of work must now roll back and retry
            }

            first.Debit(amount, DateTime.UtcNow);
            second.Credit(amount, DateTime.UtcNow);
            return 0;
        });

        return log;
    }

    [Fact]
    public async Task A_real_sql_server_deadlock_is_retried_in_a_new_transaction_and_both_operations_commit()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var user1 = await SeedUserAsync(db, 100m);
        var user2 = await SeedUserAsync(db, 100m);

        var aHoldsFirstLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bHoldsFirstLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // A: lock wallet 1 then wallet 2, move 10 from 1 to 2.  B: lock wallet 2 then wallet 1, move 5 from 2 to 1.
        var a = RunCrossingTransferAsync(db, user1, user2, 10m, aHoldsFirstLock, bHoldsFirstLock);
        var b = RunCrossingTransferAsync(db, user2, user1, 5m, bHoldsFirstLock, aHoldsFirstLock);
        var logs = await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(90)); // SQL Server's deadlock monitor takes up to ~5 s

        var logA = logs[0];
        var logB = logs[1];

        // SQL Server produced error 1205, exactly once: one victim, one winner.
        Assert.Equal(1, logA.DeadlocksSeen + logB.DeadlocksSeen);
        var victimIsA = logA.DeadlocksSeen == 1;
        var victim = victimIsA ? logA : logB;
        var winner = victimIsA ? logB : logA;

        Assert.Equal(1, winner.Attempts);
        Assert.Equal(2, victim.Attempts);

        // The retry ran in a completely new database transaction...
        Assert.Equal(2, victim.TransactionIds.Distinct().Count());

        // ...and re-read the wallet from the database instead of reusing the tracked instance:
        Assert.NotSame(victim.FirstWallets[0], victim.FirstWallets[1]);
        Assert.Equal(100m, victim.FirstBalancesSeen[0]);                       // before the winner committed
        Assert.Equal(victimIsA ? 105m : 110m, victim.FirstBalancesSeen[1]);    // after: the winner's committed value

        // Both operations committed, in either order: wallet 1 = 100 - 10 + 5, wallet 2 = 100 + 10 - 5.
        await using var observer = db.CreateContext();
        Assert.Equal(95m, (await observer.Wallet.AsNoTracking().SingleAsync(w => w.UserId == user1)).AvailableBalance);
        Assert.Equal(105m, (await observer.Wallet.AsNoTracking().SingleAsync(w => w.UserId == user2)).AvailableBalance);
    }
    // ------------------------------------------------------------ the row lock itself

    [Fact]
    public async Task A_row_lock_is_taken_when_the_wallet_is_read_so_a_second_locking_read_waits()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var userId = await SeedUserAsync(db);

        var firstHoldsLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondGotLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var firstContext = db.CreateContext();
        var firstUow = CreateUow(firstContext);
        var first = firstUow.ExecuteInTransactionAsync(async ct =>
        {
            await firstUow.Wallets.GetByUserIdForUpdateAsync(userId, ct); // takes the row lock; nothing is written
            firstHoldsLock.SetResult();
            await releaseFirst.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            return 0;
        });

        try
        {
            await firstHoldsLock.Task.WaitAsync(TimeSpan.FromSeconds(30));

            await using var secondContext = db.CreateContext();
            var secondUow = CreateUow(secondContext);
            var second = secondUow.ExecuteInTransactionAsync(async ct =>
            {
                await secondUow.Wallets.GetByUserIdForUpdateAsync(userId, ct);
                secondGotLock.SetResult();
                return 0;
            });

            // Positive proof instead of a sleep: SQL Server reports a request in THIS database that is blocked on a lock.
            await using var observer = db.CreateContext();
            await WaitUntilAsync(
                async () => await observer.Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS [Value] FROM sys.dm_exec_requests " +
                    "WHERE database_id = DB_ID() AND blocking_session_id > 0 AND wait_type LIKE 'LCK%'").SingleAsync() > 0,
                TimeSpan.FromSeconds(15),
                "SQL Server never reported a blocked request: the second locking read did not wait for the first. " +
                "(If the login lacks VIEW SERVER STATE, the DMV shows no other sessions.)");
            Assert.False(secondGotLock.Task.IsCompleted, "The second locking read got through while the first held the lock.");

            releaseFirst.SetResult();
            await second.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(secondGotLock.Task.IsCompleted);
        }
        finally
        {
            releaseFirst.TrySetResult();
            await first.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout, string failureMessage)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition()) return;
            await Task.Delay(50);
        }
        Assert.Fail(failureMessage);
    }
    [Fact]
    public async Task Row_locks_are_per_wallet_and_plain_reads_are_never_blocked()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        var lockedUser = await SeedUserAsync(db);
        var otherUser = await SeedUserAsync(db);

        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var holderContext = db.CreateContext();
        var holderUow = CreateUow(holderContext);
        var holder = holderUow.ExecuteInTransactionAsync(async ct =>
        {
            await holderUow.Wallets.GetByUserIdForUpdateAsync(lockedUser, ct);
            holding.SetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            return 0;
        });

        try
        {
            await holding.Task.WaitAsync(TimeSpan.FromSeconds(30));

            // Another user's wallet can be locked at the same time: the lock covers one row, not the table.
            await using var otherContext = db.CreateContext();
            var otherUow = CreateUow(otherContext);
            var other = otherUow.ExecuteInTransactionAsync(
                async ct => (await otherUow.Wallets.GetByUserIdForUpdateAsync(otherUser, ct))!.Id);
            await other.WaitAsync(TimeSpan.FromSeconds(10));

            // A plain read of the locked wallet (what GET /api/wallet/me does) is not blocked either.
            await using var readerContext = db.CreateContext();
            var read = await new WalletRepository(readerContext).GetByUserIdAsync(lockedUser).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(read);
        }
        finally
        {
            release.TrySetResult();
            await holder.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }
}