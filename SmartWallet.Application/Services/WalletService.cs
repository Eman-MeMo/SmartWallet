using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.DTOs.Wallet;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using System.Globalization;
using System.Security.Cryptography;

namespace SmartWallet.Application.Services;

public class WalletService(
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IWalletService
{
    private record OperationKind(
        string HashName,
        TransactionType Type,
        LedgerEntryDirection Direction,
        Action<Wallet, decimal, DateTime> ApplyToWallet)
    {
        public bool IsOutgoing => Direction == LedgerEntryDirection.Debit;
    }

    private static readonly OperationKind DepositKind = new(
        "deposit", TransactionType.Deposit, LedgerEntryDirection.Credit,
        (wallet, amount, now) => wallet.Credit(amount, now));

    private static readonly OperationKind WithdrawalKind = new(
        "withdraw", TransactionType.Withdrawal, LedgerEntryDirection.Debit,
        (wallet, amount, now) => wallet.Debit(amount, now));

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

    public Task<IdempotentResult<TransactionResultDto>> DepositAsync(
        DepositRequestDto request, string? idempotencyKey, CancellationToken cancellationToken = default)
        => ExecuteAsync(DepositKind, request.Amount, request.Description, idempotencyKey, cancellationToken);

    public Task<IdempotentResult<TransactionResultDto>> WithdrawAsync(
        WithdrawRequestDto request, string? idempotencyKey, CancellationToken cancellationToken = default)
        => ExecuteAsync(WithdrawalKind, request.Amount, request.Description, idempotencyKey, cancellationToken);

    private async Task<IdempotentResult<TransactionResultDto>> ExecuteAsync(
        OperationKind kind, decimal amount, string? rawDescription, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var key = MoneyRequestValidator.ValidateIdempotencyKey(idempotencyKey);
        MoneyRequestValidator.ValidateAmount(amount);
        var description = MoneyRequestValidator.NormalizeDescription(rawDescription);
        var hash = MoneyRequestValidator.Hash(kind.HashName, amount, description);
        var userId = currentUser.UserId;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(
                    token => ApplyAsync(kind, userId, key, hash, amount, description, token),
                    cancellationToken);
            }
            catch (DuplicateIdempotencyKeyException) when (attempt == 1)
            {
            }
        }
    }

    private async Task<IdempotentResult<TransactionResultDto>> ApplyAsync(
        OperationKind kind, Guid userId, string key, string hash, decimal amount, string? description,
        CancellationToken cancellationToken)
    {
        var wallet = await unitOfWork.Wallets.GetByUserIdForUpdateAsync(userId, cancellationToken)
            ?? throw new WalletNotFoundException();
        var currency = await unitOfWork.Currencies.GetByIdAsync(wallet.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException("The wallet currency is missing.");

        var existing = await unitOfWork.Transactions.GetByIdempotencyKeyAsync(userId, key, cancellationToken);
        if (existing is not null)
            return await ReplayAsync(existing, hash, wallet, currency, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        kind.ApplyToWallet(wallet, amount, now);
        var transaction = new Transaction
        {
            ReferenceNumber = NewReference(now),
            Type = kind.Type,
            Status = TransacStatus.Completed,
            Amount = amount,
            Description = description,
            IdempotencyKey = key,
            RequestHash = hash,
            InitiatedByUserId = userId,
            CurrencyId = wallet.CurrencyId,
            SourceWalletId = kind.IsOutgoing ? wallet.Id : null,
            DestinationWalletId = kind.IsOutgoing ? null : wallet.Id,
            CreatedAt = now,
            ProcessedAt = now
        };
        await unitOfWork.Transactions.AddAsync(transaction, cancellationToken);
        await unitOfWork.LedgerEntries.AddAsync(new LedgerEntry
        {
            Transaction = transaction,
            WalletId = wallet.Id,
            Direction = kind.Direction,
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
            DateTime.SpecifyKind(transaction.CreatedAt, DateTimeKind.Utc)
            );

    private static string NewReference(DateTime nowUtc)
        => $"TXN-{nowUtc.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";
}