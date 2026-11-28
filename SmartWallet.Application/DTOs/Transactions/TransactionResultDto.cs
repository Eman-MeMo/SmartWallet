using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.Transactions
{
    public record TransactionResultDto(
    string ReferenceNumber,
    string Type,
    string Status,
    decimal Amount,
    string CurrencyCode,
    decimal BalanceAfter,
    string? Description,
    DateTime CreatedAt);
}
