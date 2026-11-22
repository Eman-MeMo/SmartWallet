using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Abstractions;

public interface IUnitOfWork
{
    IUserRepository Users { get; }
    IGenericRepository<Currency> Currencies { get; }
    IGenericRepository<Wallet> Wallets { get; }

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

