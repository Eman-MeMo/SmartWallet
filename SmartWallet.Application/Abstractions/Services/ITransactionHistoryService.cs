using SmartWallet.Application.DTOs.TransactionHistory;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions.Services
{
    public interface ITransactionHistoryService
    {
        Task<PagedResult<TransactionDto>> GetHistoryAsync(
            TransactionHistoryQueryDto query, CancellationToken cancellationToken = default);
        Task<TransactionDetailsDto> GetDetailsAsync(string? referenceNumber, CancellationToken cancellationToken = default);
    }
}
