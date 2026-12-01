using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.TransactionHistory
{
    public record TransactionHistoryRow(
    string ReferenceNumber,
    TransactionType Type,
    TransacStatus Status,
    decimal Amount,
    string CurrencyCode,
    string? Description,
    DateTime CreatedAt,
    DateTime? ProcessedAt,
    LedgerEntryDirection Direction,
    decimal? BalanceAfter,
    string? CounterpartyEmail);
}
