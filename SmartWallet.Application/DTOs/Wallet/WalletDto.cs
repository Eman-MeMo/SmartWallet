using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.Wallet
{
    public record WalletDto(
    decimal AvailableBalance,
    string CurrencyCode,
    string Status,
    DateTime UpdatedAt);
}
