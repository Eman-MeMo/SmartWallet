using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public static class WalletTestData
{
    public static async Task<(AppUser User, Wallet Wallet)> AddUserWithWalletAsync(
        SmartWalletContext db,
        string email,
        decimal balance = 0m,
        WalletStatus status = WalletStatus.Active,
        string currencyCode = "EGP")
    {
        var currency = await db.Currency.SingleOrDefaultAsync(c => c.Code == currencyCode);
        if (currency is null)
        {
            currency = new Currency { Code = currencyCode, Name = currencyCode };
            db.Currency.Add(currency);
            await db.SaveChangesAsync();
        }

        var now = DateTime.UtcNow;
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            FirstName = "Test",
            LastName = "User",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        var wallet = new Wallet
        {
            UserId = user.Id,
            CurrencyId = currency.Id,
            AvailableBalance = balance,
            Status = status,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Users.Add(user);
        db.Wallet.Add(wallet);
        await db.SaveChangesAsync();
        return (user, wallet);
    }

    public static Transaction NewDeposit(Guid userId, Wallet wallet, string idempotencyKey, string reference, decimal amount = 10m)
        => new()
        {
            ReferenceNumber = reference,
            Type = TransactionType.Deposit,
            Status = TransacStatus.Completed,
            Amount = amount,
            IdempotencyKey = idempotencyKey,
            RequestHash = "hash",
            InitiatedByUserId = userId,
            CurrencyId = wallet.CurrencyId,
            DestinationWalletId = wallet.Id,
            CreatedAt = DateTime.UtcNow,
            ProcessedAt = DateTime.UtcNow
        };
}
