using System.Linq.Expressions;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;

namespace SmartWallet.UnitTests.TestDoubles;

public class FakeRepository<T> : IGenericRepository<T> where T : class
{
    public virtual Task<T?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public virtual Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public virtual Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public virtual Task AddAsync(T entity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public virtual Task AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public virtual void Update(T entity) => throw new NotSupportedException();
    public virtual void Remove(T entity) => throw new NotSupportedException();
}

public class FakeWalletRepository : FakeRepository<Wallet>, IWalletRepository
{
    /// <summary>The single wallet "stored" in this fake database.</summary>
    public Wallet? Stored { get; set; }

    public Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
        => Task.FromResult(Stored is not null && Stored.UserId == userId ? Stored : null);

    public Task<Wallet?> GetByUserIdForUpdateAsync(Guid userId, CancellationToken cancellationToken = default)
        => GetByUserIdAsync(userId, cancellationToken);
}

public class FakeTransactionRepository : FakeRepository<Transaction>, ITransactionRepository
{
    public Task<Transaction?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}

public class FakeCurrentUser : ICurrentUser
{
    public Guid UserId { get; set; } = Guid.NewGuid();
}

public class FakeUnitOfWork : IUnitOfWork
{
    public FakeWalletRepository WalletRepository { get; } = new();

    public IUserRepository Users { get; set; } = null!;
    public IGenericRepository<Currency> Currencies { get; } = new FakeRepository<Currency>();
    public IWalletRepository Wallets => WalletRepository;
    public ITransactionRepository Transactions { get; } = new FakeTransactionRepository();
    public IGenericRepository<LedgerEntry> LedgerEntries { get; } = new FakeRepository<LedgerEntry>();

    public int SaveCount { get; private set; }

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        => work(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}