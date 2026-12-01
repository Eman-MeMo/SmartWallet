using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SmartWallet.Application.Services
{
    public class TransactionHistoryService(IUnitOfWork unitOfWork, ICurrentUser currentUser) : ITransactionHistoryService
    {
        private const int DefaultPageSize = 20;
        private const int MaxPageSize = 100;
        private const int MaxPage = 100_000; 
        private const int MaxReferenceLength = 40;

        private static readonly string[] InstantFormats =
        [
            "yyyy-MM-dd",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ssK",
        "yyyy-MM-ddTHH:mm:ss.FFFFFFF",
        "yyyy-MM-ddTHH:mm:ss.FFFFFFFK"
        ];

        public async Task<PagedResult<TransactionDto>> GetHistoryAsync(
            TransactionHistoryQueryDto query, CancellationToken cancellationToken = default)
        {
            var page = query.Page ?? 1;
            var pageSize = query.PageSize ?? DefaultPageSize;
            if (page < 1 || page > MaxPage)
                throw new InvalidRequestException($"page must be between 1 and {MaxPage}.");
            if (pageSize < 1 || pageSize > MaxPageSize)
                throw new InvalidRequestException($"pageSize must be between 1 and {MaxPageSize}.");

            var filter = new TransactionFilter(
                ParseEnum<TransactionType>(query.Type, "type"),
                ParseEnum<TransacStatus>(query.Status, "status"),
                ParseInstant(query.From, "from"),
                ParseInstant(query.To, "to"));
            if (filter.FromUtc >= filter.ToUtc)
                throw new InvalidRequestException("'from' must be earlier than 'to'.");

            var wallet = await unitOfWork.Wallets.GetByUserIdAsync(currentUser.UserId, cancellationToken)
                ?? throw new WalletNotFoundException();

            var result = await unitOfWork.Transactions.GetHistoryAsync(wallet.Id, filter, page, pageSize, cancellationToken);

            var totalPages = (int)Math.Ceiling(result.TotalCount / (double)pageSize);
            return new PagedResult<TransactionDto>(
                result.Rows.Select(ToDto).ToList(), page, pageSize, result.TotalCount, totalPages);
        }

        public async Task<TransactionDetailsDto> GetDetailsAsync(
            string? referenceNumber, CancellationToken cancellationToken = default)
        {
            var reference = referenceNumber?.Trim();
            if (string.IsNullOrEmpty(reference) || reference.Length > MaxReferenceLength)
                throw new TransactionNotFoundException();

            var wallet = await unitOfWork.Wallets.GetByUserIdAsync(currentUser.UserId, cancellationToken)
                ?? throw new WalletNotFoundException();

            var row = await unitOfWork.Transactions.GetForWalletAsync(wallet.Id, reference, cancellationToken)
                ?? throw new TransactionNotFoundException();

            return new TransactionDetailsDto(
                row.ReferenceNumber, row.Type.ToString(), row.Status.ToString(), row.Direction.ToString(),
                row.Amount, row.CurrencyCode, row.BalanceAfter, MaskedCounterparty(row),
                row.Description, AsUtc(row.CreatedAt), row.ProcessedAt is { } processed ? AsUtc(processed) : null);
        }

        private static TransactionDto ToDto(TransactionHistoryRow row)
            => new(
                row.ReferenceNumber, row.Type.ToString(), row.Status.ToString(), row.Direction.ToString(),
                row.Amount, row.CurrencyCode, row.BalanceAfter, MaskedCounterparty(row),
                row.Description, AsUtc(row.CreatedAt));

        private static string? MaskedCounterparty(TransactionHistoryRow row)
            => row.CounterpartyEmail is null ? null : EmailMasker.Mask(row.CounterpartyEmail);

        private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

        private static T? ParseEnum<T>(string? value, string name) where T : struct, Enum
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return null;

            foreach (var candidate in Enum.GetNames<T>())
                if (string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase))
                    return Enum.Parse<T>(candidate);

            throw new InvalidRequestException($"Unknown {name}. Allowed values: {string.Join(", ", Enum.GetNames<T>())}.");
        }

        private static DateTime? ParseInstant(string? value, string name)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return null;

            if (!DateTimeOffset.TryParseExact(
                    trimmed, InstantFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
                throw new InvalidRequestException(
                    $"'{name}' must be an ISO 8601 date or date-time, for example 2026-11-01 or 2026-11-01T10:30:00Z (UTC when no offset is given).");

            return parsed.UtcDateTime;
        }
    }
}
