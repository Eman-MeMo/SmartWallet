using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Domain.Exceptions;

namespace SmartWallet.Application.Services;

public class TransferService(
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : ITransferService
{
    public async Task<IdempotentResult<TransactionResultDto>> TransferAsync(
        TransferRequestDto request, string? idempotencyKey, CancellationToken cancellationToken = default)
    {
        var key = MoneyRequestValidator.ValidateIdempotencyKey(idempotencyKey);
        var recipientEmail = ValidateRecipientEmail(request.RecipientEmail);
        MoneyRequestValidator.ValidateAmount(request.Amount); 
        var description = MoneyRequestValidator.NormalizeDescription(request.Description);
        var hash = MoneyRequestValidator.Hash($"transfer:{recipientEmail}", request.Amount, description);
        var senderId = currentUser.UserId;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(
                    token => ApplyAsync(senderId, recipientEmail, key, hash, request.Amount, description, token),
                    cancellationToken);
            }
            catch (DuplicateIdempotencyKeyException) when (attempt == 1)
            {
            }
        }
    }

    private async Task<IdempotentResult<TransactionResultDto>> ApplyAsync(
        Guid senderId, string recipientEmail, string key, string hash, decimal amount, string? description,
        CancellationToken cancellationToken)
    {
        var existing = await unitOfWork.Transactions.GetByIdempotencyKeyAsync(senderId, key, cancellationToken);
        if (existing is not null)
            return await ReplayAsync(existing, hash, cancellationToken);

        var recipient = await unitOfWork.Users.GetByEmailAsync(recipientEmail, cancellationToken);
        if (recipient is null || !recipient.IsActive)
            throw new RecipientNotFoundException();
        if (recipient.Id == senderId)
            throw new SelfTransferException();

        var senderInfo = await unitOfWork.Wallets.GetByUserIdAsync(senderId, cancellationToken)
            ?? throw new WalletNotFoundException();
        var recipientInfo = await unitOfWork.Wallets.GetByUserIdAsync(recipient.Id, cancellationToken)
            ?? throw new RecipientNotFoundException();

        if (senderInfo.CurrencyId != recipientInfo.CurrencyId)
            throw new CurrencyMismatchException();
        var lockOrder = new[]
        {
            (UserId: senderId, WalletId: senderInfo.Id),
            (UserId: recipient.Id, WalletId: recipientInfo.Id)
        }.OrderBy(x => x.WalletId).ToArray();

        Wallet? sender = null;
        Wallet? receiver = null;
        foreach (var (userId, _) in lockOrder)
        {
            var locked = await unitOfWork.Wallets.GetByUserIdForUpdateAsync(userId, cancellationToken);
            if (userId == senderId) sender = locked; else receiver = locked;
        }
        if (sender is null) throw new WalletNotFoundException();
        if (receiver is null) throw new RecipientNotFoundException();

        existing = await unitOfWork.Transactions.GetByIdempotencyKeyAsync(senderId, key, cancellationToken);
        if (existing is not null)
            return await ReplayAsync(existing, hash, cancellationToken);

        if (receiver.Status != WalletStatus.Active)
            throw new RecipientNotFoundException();

        var currency = await unitOfWork.Currencies.GetByIdAsync(sender.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException("The wallet currency is missing.");

        var now = timeProvider.GetUtcNow().UtcDateTime;

        sender.Debit(amount, now);
        receiver.Credit(amount, now);

        var transaction = new Transaction
        {
            ReferenceNumber = NewReference(now),
            Type = TransactionType.Transfer,
            Status = TransacStatus.Completed,
            Amount = amount,
            Description = description,
            IdempotencyKey = key,
            RequestHash = hash,
            InitiatedByUserId = senderId,
            CurrencyId = sender.CurrencyId,
            SourceWalletId = sender.Id,
            DestinationWalletId = receiver.Id,
            CreatedAt = now,
            ProcessedAt = now
        };
        await unitOfWork.Transactions.AddAsync(transaction, cancellationToken);
        await unitOfWork.LedgerEntries.AddAsync(new LedgerEntry
        {
            Transaction = transaction,
            WalletId = sender.Id,
            Direction = LedgerEntryDirection.Debit,
            Amount = amount,
            BalanceAfter = sender.AvailableBalance,
            CreatedAt = now
        }, cancellationToken);
        await unitOfWork.LedgerEntries.AddAsync(new LedgerEntry
        {
            Transaction = transaction,
            WalletId = receiver.Id,
            Direction = LedgerEntryDirection.Credit,
            Amount = amount,
            BalanceAfter = receiver.AvailableBalance,
            CreatedAt = now
        }, cancellationToken);

        return new IdempotentResult<TransactionResultDto>(
            ToResult(transaction, currency.Code, sender.AvailableBalance), Replayed: false);
    }

    private async Task<IdempotentResult<TransactionResultDto>> ReplayAsync(
        Transaction existing, string hash, CancellationToken cancellationToken)
    {
        if (existing.RequestHash != hash)
            throw new IdempotencyConflictException();

        var currency = await unitOfWork.Currencies.GetByIdAsync(existing.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException("The transaction currency is missing.");
        var senderEntries = await unitOfWork.LedgerEntries.FindAsync(
            e => e.TransactionId == existing.Id && e.WalletId == existing.SourceWalletId, cancellationToken);

        return new IdempotentResult<TransactionResultDto>(
            ToResult(existing, currency.Code, senderEntries.Single().BalanceAfter), Replayed: true);
    }

    private static string ValidateRecipientEmail(string? email)
    {
        var trimmed = email?.Trim();
        if (string.IsNullOrEmpty(trimmed) ||
            trimmed.Length > 256 ||
            !MailAddress.TryCreate(trimmed, out var parsed) ||
            !string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidRequestException("A valid recipient email is required.");

        return trimmed.ToLowerInvariant();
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