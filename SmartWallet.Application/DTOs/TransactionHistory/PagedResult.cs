using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.TransactionHistory
{
    public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);
}
