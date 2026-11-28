using SmartWallet.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions.Repositories
{
    public interface IWalletRepository : IGenericRepository<Wallet>
    {
        Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
        Task<Wallet?> GetByUserIdForUpdateAsync(Guid userId, CancellationToken cancellationToken = default);
    }
}
