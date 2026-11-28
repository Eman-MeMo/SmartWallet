using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.DTOs.Wallet;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SmartWallet.Application.Services;

public class WalletService(IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider timeProvider) : IWalletService
{
    public async Task<WalletDto> GetMyWalletAsync(CancellationToken cancellationToken = default)
    {
        var wallet = await unitOfWork.Wallets.GetByUserIdAsync(currentUser.UserId, cancellationToken)
            ?? throw new WalletNotFoundException();

        return new WalletDto(
            wallet.AvailableBalance,
            wallet.Currency.Code,
            wallet.Status.ToString(),
            DateTime.SpecifyKind(wallet.UpdatedAt, DateTimeKind.Utc));
    }
    public async Task<IdempotentResult<TransactionResultDto>> DepositAsync(
        DepositRequestDto request, string? idempotencyKey, CancellationToken cancellationToken = default)
    {
        var key = MoneyRequestValidator.ValidateIdempotencyKey(idempotencyKey);
        MoneyRequestValidator.ValidateAmount(request.Amount);
        var description = MoneyRequestValidator.NormalizeDescription(request.Description);
        var hash = MoneyRequestValidator.Hash("deposit", request.Amount, description);
        var userId = currentUser.UserId;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(
                    token => ApplyDepositAsync(userId, key, hash, request.Amount, description, token),
                    cancellationToken);
            }
            catch (DuplicateIdempotencyKeyException) when (attempt == 1)
            {
            }
        }
    }

    private async Task<IdempotentResult<TransactionResultDto>> ApplyDepositAsync(
        Guid userId, string key, string hash, decimal amount, string? description, CancellationToken cancellationToken)
    {
        var wallet = await unitOfWork.Wallets.GetByUserIdForUpdateAsync(userId, cancellationToken)
            ?? throw new WalletNotFoundException();
        var currency = await unitOfWork.Currencies.GetByIdAsync(wallet.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException("The wallet currency is missing.");

        var existing = await unitOfWork.Transactions.GetByIdempotencyKeyAsync(userId, key, cancellationToken);
        if (existing is not null)
            return await ReplayAsync(existing, hash, wallet, currency, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        wallet.Credit(amount, now);

        var transaction = new Transaction
        {
            ReferenceNumber = NewReference(now),
            Type = TransactionType.Deposit,
            Status = TransacStatus.Completed,
            Amount = amount,
            Description = description,
            IdempotencyKey = key,
            RequestHash = hash,
            InitiatedByUserId = userId,
            CurrencyId = wallet.CurrencyId,
            DestinationWalletId = wallet.Id,
            CreatedAt = now,
            ProcessedAt = now
        };
        await unitOfWork.Transactions.AddAsync(transaction, cancellationToken);
        await unitOfWork.LedgerEntries.AddAsync(new LedgerEntry
        {
            Transaction = transaction,
            WalletId = wallet.Id,
            Direction = LedgerEntryDirection.Credit,
            Amount = amount,
            BalanceAfter = wallet.AvailableBalance,
            CreatedAt = now
        }, cancellationToken);

        return new IdempotentResult<TransactionResultDto>(
            ToResult(transaction, currency.Code, wallet.AvailableBalance), Replayed: false);
    }

    private async Task<IdempotentResult<TransactionResultDto>> ReplayAsync(
        Transaction existing, string hash, Wallet wallet, Currency currency, CancellationToken cancellationToken)
    {
        if (existing.RequestHash != hash)
            throw new IdempotencyConflictException();

        var entries = await unitOfWork.LedgerEntries.FindAsync(
            e => e.TransactionId == existing.Id && e.WalletId == wallet.Id, cancellationToken);

        return new IdempotentResult<TransactionResultDto>(
            ToResult(existing, currency.Code, entries.Single().BalanceAfter), Replayed: true);
    }

    private static TransactionResultDto ToResult(Transaction transaction, string currencyCode, decimal balanceAfter)
        => new(
            transaction.ReferenceNumber,
            transaction.Type.ToString(),
            transaction.Status.ToString(),
            transaction.Amount,
            currencyCode,
            balanceAfter,
            transaction.Description,
            DateTime.SpecifyKind(transaction.CreatedAt, DateTimeKind.Utc));

    private static string NewReference(DateTime nowUtc)
        => $"TXN-{nowUtc.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";
}