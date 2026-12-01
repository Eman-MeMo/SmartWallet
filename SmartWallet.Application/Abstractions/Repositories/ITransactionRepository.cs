using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions.Repositories
{
    public interface ITransactionRepository : IGenericRepository<Transaction>
    {
        Task<Transaction?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken cancellationToken = default);

        Task<TransactionHistoryPage> GetHistoryAsync(
            int walletId, TransactionFilter filter, int page, int pageSize, CancellationToken cancellationToken = default);

        Task<TransactionHistoryRow?> GetForWalletAsync(
            int walletId, string referenceNumber, CancellationToken cancellationToken = default);
    }
}
