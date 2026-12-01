using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Domain.Entities;
using System.Linq.Expressions;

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

public class FakeUserRepository : FakeRepository<AppUser>, IUserRepository
{
    public Task<IReadOnlyList<string>> AddAsync(AppUser user, string password, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<AppUser?> GetByEmailAsync(string email, CancellationToken cancellationToken)
        => Task.FromResult(Items.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));
    public Task<bool> CheckPasswordAsync(AppUser user, string password, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
}

public class FakeWalletRepository : FakeRepository<Wallet>, IWalletRepository
{
    /// <summary>Convenience for tests with a single wallet.</summary>
    public Wallet? Stored
    {
        get => Items.FirstOrDefault();
        set
        {
            Items.Clear();
            if (value is not null) Items.Add(value);
        }
    }

    /// <summary>User ids in the order their wallets were row-locked.</summary>
    public List<Guid> LockedUserIds { get; } = [];

    public Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
        => Task.FromResult(Items.FirstOrDefault(w => w.UserId == userId));

    public Task<Wallet?> GetByUserIdForUpdateAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        LockedUserIds.Add(userId);
        return GetByUserIdAsync(userId, cancellationToken);
    }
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

    // ---- history (the service only validates, maps and delegates, so the fake just records the call) ----
    public TransactionHistoryPage PageToReturn { get; set; } = new([], 0);
    public TransactionHistoryRow? RowToReturn { get; set; }
    public int HistoryCalls { get; private set; }
    public (int WalletId, TransactionFilter Filter, int Page, int PageSize)? LastHistoryCall { get; private set; }
    public (int WalletId, string Reference)? LastDetailsCall { get; private set; }

    public Task<TransactionHistoryPage> GetHistoryAsync(
        int walletId, TransactionFilter filter, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        HistoryCalls++;
        LastHistoryCall = (walletId, filter, page, pageSize);
        return Task.FromResult(PageToReturn);
    }

    public Task<TransactionHistoryRow?> GetForWalletAsync(
        int walletId, string referenceNumber, CancellationToken cancellationToken = default)
    {
        LastDetailsCall = (walletId, referenceNumber);
        return Task.FromResult(RowToReturn);
    }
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
    public FakeUserRepository UserRepository { get; } = new();
    public FakeWalletRepository WalletRepository { get; } = new();
    public FakeTransactionRepository TransactionRepository { get; } = new();
    public FakeLedgerEntryRepository LedgerRepository { get; } = new();
    public FakeCurrencyRepository CurrencyRepository { get; } = new();

    public IUserRepository Users => UserRepository;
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