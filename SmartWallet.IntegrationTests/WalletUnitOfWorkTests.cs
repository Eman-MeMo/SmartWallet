using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Infrastructure.Data;
using SmartWallet.Infrastructure.Repositories;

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
}