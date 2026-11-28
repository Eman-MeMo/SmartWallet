using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Infrastructure.Repositories
{
    public class WalletRepository(SmartWalletContext context): GenericRepository<Wallet>(context), IWalletRepository
    {
        public Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
        => _dbSet.AsNoTracking()
        .Include(w => w.Currency)
        .SingleOrDefaultAsync(w => w.UserId == userId, cancellationToken);
        public async Task<Wallet?> GetByUserIdForUpdateAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            if (_context.Database.CurrentTransaction is null)
                throw new InvalidOperationException(
                    "Row locks need an active database transaction. Use IUnitOfWork.ExecuteInTransactionAsync.");

            // Lock the row for update
            IQueryable<Wallet> query = _context.Database.IsSqlServer()
                ? _dbSet.FromSqlInterpolated($"SELECT * FROM [Wallet] WITH (UPDLOCK, ROWLOCK) WHERE [UserId] = {userId}")
                : _dbSet.Where(w => w.UserId == userId);

            return await query.SingleOrDefaultAsync(cancellationToken);
        }
    }
}
