using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;

namespace SmartWallet.IntegrationTests;

public static class HistoryTestData
{
    /// <summary>
    /// Inserts a Completed (or given-status) transaction plus its ledger entry directly into the database, with a
    /// controlled CreatedAt. Withdrawals are outgoing; every other type is incoming (money into this wallet).
    /// </summary>
    public static async Task<string> SeedTransactionAsync(
        TestApp app, string email, TransactionType type, decimal amount, DateTime createdAtUtc,
        TransacStatus status = TransacStatus.Completed, string? description = null)
    {
        await using var db = app.Db.CreateContext();
        var wallet = await db.Wallet.SingleAsync(w => w.User.Email == email);

        var reference = $"TXN-SEED-{Guid.NewGuid():N}"[..28];
        var outgoing = type == TransactionType.Withdrawal;
        var transaction = new Transaction
        {
            ReferenceNumber = reference,
            Type = type,
            Status = status,
            Amount = amount,
            Description = description,
            IdempotencyKey = $"seed-{Guid.NewGuid():N}",
            RequestHash = "seed",
            InitiatedByUserId = wallet.UserId,
            CurrencyId = wallet.CurrencyId,
            SourceWalletId = outgoing ? wallet.Id : null,
            DestinationWalletId = outgoing ? null : wallet.Id,
            CreatedAt = createdAtUtc,
            ProcessedAt = createdAtUtc
        };
        db.Transaction.Add(transaction);
        db.LedgerEntry.Add(new LedgerEntry
        {
            Transaction = transaction,
            WalletId = wallet.Id,
            Direction = outgoing ? LedgerEntryDirection.Debit : LedgerEntryDirection.Credit,
            Amount = amount,
            BalanceAfter = amount,
            CreatedAt = createdAtUtc
        });
        await db.SaveChangesAsync();
        return reference;
    }
}