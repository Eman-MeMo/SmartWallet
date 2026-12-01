using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.TransactionHistory
{
    public record TransactionHistoryPage(IReadOnlyList<TransactionHistoryRow> Rows, int TotalCount);
}
