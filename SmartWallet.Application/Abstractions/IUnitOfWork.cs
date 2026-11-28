using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Abstractions;

public interface IUnitOfWork
{
    IUserRepository Users { get; }
    IGenericRepository<Currency> Currencies { get; }
    IWalletRepository Wallets { get; }
    ITransactionRepository Transactions { get; }
    IGenericRepository<LedgerEntry> LedgerEntries { get; }
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

