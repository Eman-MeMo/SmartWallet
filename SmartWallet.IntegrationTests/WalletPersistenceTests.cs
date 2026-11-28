using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;

namespace SmartWallet.IntegrationTests;

public class WalletPersistenceTests
{
    [Fact]
    public async Task Idempotency_key_is_unique_per_user_not_globally()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        await using var context = db.CreateContext();
        var (userA, walletA) = await WalletTestData.AddUserWithWalletAsync(context, "a@example.com");
        var (userB, walletB) = await WalletTestData.AddUserWithWalletAsync(context, "b@example.com");

        // Same key, different users: allowed.
        context.Transaction.Add(WalletTestData.NewDeposit(userA.Id, walletA, "key-1", "TXN-A1"));
        context.Transaction.Add(WalletTestData.NewDeposit(userB.Id, walletB, "key-1", "TXN-B1"));
        await context.SaveChangesAsync();

        // Same key, same user: rejected by the unique index.
        context.Transaction.Add(WalletTestData.NewDeposit(userA.Id, walletA, "key-1", "TXN-A2"));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Reference_number_must_be_unique()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        await using var context = db.CreateContext();
        var (user, wallet) = await WalletTestData.AddUserWithWalletAsync(context, "a@example.com");

        context.Transaction.Add(WalletTestData.NewDeposit(user.Id, wallet, "key-1", "TXN-SAME"));
        await context.SaveChangesAsync();

        context.Transaction.Add(WalletTestData.NewDeposit(user.Id, wallet, "key-2", "TXN-SAME"));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Concurrent_wallet_updates_are_detected_by_the_version_token()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        await using var setup = db.CreateContext();
        var (user, _) = await WalletTestData.AddUserWithWalletAsync(setup, "a@example.com", balance: 100m);

        await using var first = db.CreateContext();
        await using var second = db.CreateContext();
        var walletInFirst = await first.Wallet.SingleAsync(w => w.UserId == user.Id);
        var walletInSecond = await second.Wallet.SingleAsync(w => w.UserId == user.Id);

        walletInFirst.Credit(5m, DateTime.UtcNow);
        await first.SaveChangesAsync();

        walletInSecond.Credit(7m, DateTime.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Ledger_entry_is_unique_per_transaction_and_wallet()
    {
        await using var db = await SqlServerTestDb.CreateAsync();
        await using var context = db.CreateContext();
        var (user, wallet) = await WalletTestData.AddUserWithWalletAsync(context, "a@example.com");
        var transaction = WalletTestData.NewDeposit(user.Id, wallet, "key-1", "TXN-1");
        context.Transaction.Add(transaction);
        await context.SaveChangesAsync();

        LedgerEntry Entry() => new()
        {
            TransactionId = transaction.Id,
            WalletId = wallet.Id,
            Direction = LedgerEntryDirection.Credit,
            Amount = 10m,
            BalanceAfter = 10m,
            CreatedAt = DateTime.UtcNow
        };

        context.LedgerEntry.Add(Entry());
        await context.SaveChangesAsync();

        context.LedgerEntry.Add(Entry());
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }
}
