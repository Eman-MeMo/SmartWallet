using System.Linq.Expressions;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;

namespace SmartWallet.UnitTests.TestDoubles;

/// <summary>In-memory repository: whatever is added can be found again.</summary>
public class FakeRepository<T> : IGenericRepository<T> where T : class
{
    public List<T> Items { get; } = [];

    public virtual Task<T?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public virtual Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<T>>(Items.ToList());
    public virtual Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<T>>(Items.Where(predicate.Compile()).ToList());
    public virtual Task AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        Items.Add(entity);
        return Task.CompletedTask;
    }
    public virtual Task AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        Items.AddRange(entities);
        return Task.CompletedTask;
    }
    public virtual void Update(T entity) { }
    public virtual void Remove(T entity) => Items.Remove(entity);
}

public class FakeCurrencyRepository : FakeRepository<Currency>
{
    public FakeCurrencyRepository() => Items.Add(new Currency { Id = 1, Code = "EGP", Name = "Egyptian Pound" });

    public override Task<Currency?> GetByIdAsync(object id, CancellationToken cancellationToken = default)
        => Task.FromResult(Items.SingleOrDefault(c => c.Id == Convert.ToInt32(id)));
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
    public override Task AddAsync(Transaction entity, CancellationToken cancellationToken = default)
    {
        entity.Id = Items.Count + 1; // the database would assign this
        return base.AddAsync(entity, cancellationToken);
    }

    public Task<Transaction?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken cancellationToken = default)
        => Task.FromResult(Items.FirstOrDefault(t => t.InitiatedByUserId == userId && t.IdempotencyKey == idempotencyKey));
}

public class FakeLedgerEntryRepository : FakeRepository<LedgerEntry>
{
    public override Task AddAsync(LedgerEntry entity, CancellationToken cancellationToken = default)
    {
        if (entity.Transaction is not null)
            entity.TransactionId = entity.Transaction.Id; // EF would fix this up on save
        return base.AddAsync(entity, cancellationToken);
    }
}

public class FakeCurrentUser : ICurrentUser
{
    public Guid UserId { get; set; } = Guid.NewGuid();
}

public sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
}

public class FakeUnitOfWork : IUnitOfWork
{
    public FakeWalletRepository WalletRepository { get; } = new();
    public FakeTransactionRepository TransactionRepository { get; } = new();
    public FakeLedgerEntryRepository LedgerRepository { get; } = new();
    public FakeCurrencyRepository CurrencyRepository { get; } = new();

    public IUserRepository Users { get; set; } = null!;
    public IGenericRepository<Currency> Currencies => CurrencyRepository;
    public IWalletRepository Wallets => WalletRepository;
    public ITransactionRepository Transactions => TransactionRepository;
    public IGenericRepository<LedgerEntry> LedgerEntries => LedgerRepository;

    public int SaveCount { get; private set; }

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        => work(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}