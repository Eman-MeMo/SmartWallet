using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.TransactionHistory
{
    public record TransactionDetailsDto(
    string ReferenceNumber,
    string Type,
    string Status,
    string Direction,
    decimal Amount,
    string CurrencyCode,
    decimal? BalanceAfter,
    string? Counterparty,
    string? Description,
    DateTime CreatedAt,
    DateTime? ProcessedAt);
}
