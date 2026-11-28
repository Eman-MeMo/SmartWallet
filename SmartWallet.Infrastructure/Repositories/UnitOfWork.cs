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
        IWalletRepository wallets,
        ITransactionRepository transactions,
        IGenericRepository<LedgerEntry> ledgerEntries)
    {
        _context = context;
        Users = users;
        Currencies = currencies;
        Wallets = wallets;
        Transactions = transactions;
        LedgerEntries = ledgerEntries;
    }

    public IUserRepository Users { get; }
    public IGenericRepository<Currency> Currencies { get; }
    public IWalletRepository Wallets { get; }
    public ITransactionRepository Transactions { get; }
    public IGenericRepository<LedgerEntry> LedgerEntries { get; }
    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("A database transaction is already in progress.");

        for (var attempt = 1; ; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await work(cancellationToken);
                try
                {
                    await _context.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException && IsIdempotencyViolation(exception))
                {
                    throw new DuplicateIdempotencyKeyException(exception);
                }
                catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException && !IsDeadlock(exception))
                {
                    throw new PersistenceException(exception);
                }
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (Exception exception)
            {
                try { await transaction.RollbackAsync(CancellationToken.None); }
                catch {  }
                _context.ChangeTracker.Clear();

                if (!IsTransient(exception)) throw;
                if (attempt >= 3) throw new ConcurrencyConflictException(exception);
            }
        }
    }
    private static bool IsTransient(Exception exception)
        => exception is DbUpdateConcurrencyException || IsDeadlock(exception);

    private static bool IsDeadlock(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is SqlException { Number: 1205 }) // SqlServerDeadlockVictim
                return true;
        return false;
    }

    private static bool IsIdempotencyViolation(DbUpdateException exception)
        => exception.InnerException is { } inner
           && inner.Message.Contains("IdempotencyKey", StringComparison.OrdinalIgnoreCase)
           && (inner is SqlException { Number: 2601 or 2627 }
               || inner.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase));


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



