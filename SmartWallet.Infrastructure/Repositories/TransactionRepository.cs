using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Infrastructure.Repositories
{
    public class TransactionRepository(SmartWalletContext context)
    : GenericRepository<Transaction>(context), ITransactionRepository
    {
        public async Task<Transaction?> GetByIdempotencyKeyAsync(
            Guid userId, string idempotencyKey, CancellationToken cancellationToken = default)
            => await _dbSet.AsNoTracking().SingleOrDefaultAsync(
                t => t.InitiatedByUserId == userId && t.IdempotencyKey == idempotencyKey, cancellationToken);
    }
}
