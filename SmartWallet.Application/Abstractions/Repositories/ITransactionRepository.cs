using SmartWallet.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions.Repositories
{
    public interface ITransactionRepository : IGenericRepository<Transaction>
    {
        Task<Transaction?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken cancellationToken = default);
    }
}
