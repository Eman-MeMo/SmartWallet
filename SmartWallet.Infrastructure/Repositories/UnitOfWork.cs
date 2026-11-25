using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Application.Exceptions;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.Infrastructure.Repositories;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly SmartWalletContext _context;

    public UnitOfWork(
        SmartWalletContext context,
        IUserRepository users,
        IGenericRepository<Currency> currencies,
        IGenericRepository<Wallet> wallets)
    {
        _context = context;
        Users = users;
        Currencies = currencies;
        Wallets = wallets;
    }

    public IUserRepository Users { get; }
    public IGenericRepository<Currency> Currencies { get; }
    public IGenericRepository<Wallet> Wallets { get; }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException sql &&
            (sql.Number == 2601 || sql.Number == 2627) &&
            (sql.Message.Contains("EmailIndex", StringComparison.OrdinalIgnoreCase) ||
             sql.Message.Contains("UserNameIndex", StringComparison.OrdinalIgnoreCase)))
        {
            throw new DuplicateEmailException(exception);
        }
        catch (DbUpdateException exception)
        {
            throw new PersistenceException(exception);
        }
    }
}



