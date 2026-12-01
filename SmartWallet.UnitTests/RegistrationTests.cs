using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Application.Exceptions;
using SmartWallet.Application.Services;
using SmartWallet.Domain.Entities;
using System.Linq.Expressions;
namespace SmartWallet.UnitTests;

public class RegistrationTests
{
    private abstract class FakeRepository<T> : IGenericRepository<T> where T : class
    {
        public virtual Task<T?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public virtual Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public virtual Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public virtual Task AddAsync(T entity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public virtual Task AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public virtual void Update(T entity) => throw new NotSupportedException();
        public virtual void Remove(T entity) => throw new NotSupportedException();
    }

    private sealed class Repository : IUserRepository
    {
        public int Calls; public AppUser? User; public AppUser? LoginUser; public bool PasswordValid; public IReadOnlyList<string> Errors = Array.Empty<string>(); public bool Exists;
        public Task<AppUser?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppUser>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppUser>> FindAsync(Expression<Func<AppUser, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddAsync(AppUser user, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddRangeAsync(IEnumerable<AppUser> users, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Update(AppUser user) => throw new NotSupportedException();
        public void Remove(AppUser user) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> AddAsync(AppUser user, string password, CancellationToken cancellationToken) { Calls++; User = user; return Task.FromResult(Errors); }
        public Task<AppUser?> GetByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult(LoginUser);
        public Task<bool> CheckPasswordAsync(AppUser user, string password, CancellationToken cancellationToken) => Task.FromResult(PasswordValid);
        public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
        public Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Exists);
    }

    private sealed class CurrencyRepository : FakeRepository<Currency>
    {
        public override Task<IReadOnlyList<Currency>> FindAsync(Expression<Func<Currency, bool>> predicate, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Currency>>(new[] { new Currency { Id = 1, Code = "EGP", Name = "Egyptian pound" } });
    }

    private sealed class WalletRepository : FakeRepository<Wallet>, IWalletRepository
    {
        public Wallet? Added;
        public override Task AddAsync(Wallet entity, CancellationToken cancellationToken = default) { Added = entity; return Task.CompletedTask; }
        public Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Wallet?> GetByUserIdForUpdateAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class TransactionRepository : FakeRepository<Transaction>, ITransactionRepository
    {
        public Task<Transaction?> GetByIdempotencyKeyAsync(Guid userId, string idempotencyKey, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TransactionHistoryPage> GetHistoryAsync(int walletId, TransactionFilter filter, int page, int pageSize, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<TransactionHistoryRow?> GetForWalletAsync(int walletId, string referenceNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class LedgerEntryRepository : FakeRepository<LedgerEntry> { }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public IUserRepository Users { get; set; } = null!;
        public IGenericRepository<Currency> Currencies { get; } = new CurrencyRepository();
        public IWalletRepository Wallets { get; } = new WalletRepository();
        public ITransactionRepository Transactions { get; } = new TransactionRepository();
        public IGenericRepository<LedgerEntry> LedgerEntries { get; } = new LedgerEntryRepository();
        public int Calls; public bool Fail; public bool Duplicate;
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) { Calls++; if (Duplicate) throw new DuplicateEmailException(new Exception()); if (Fail) throw new PersistenceException(new Exception()); return Task.CompletedTask; }
    }

    private static RegisterRequestDto Valid() => new() { FirstName = " Jane ", LastName = " Doe ", Email = " jane@example.com ", PhoneNumber = " 01234567890 ", Password = "Password1!", ConfirmPassword = "Password1!" };
    [Fact]
    public async Task Invalid_request_does_not_reach_repository()
    {
        var repo = new Repository(); var uow = new UnitOfWork { Users = repo };
        var request = Valid(); request.FirstName = " "; request.Email = "bad"; request.ConfirmPassword = "different";
        var result = await new RegistrationService(uow).RegisterAsync(request);
        Assert.False(result.Succeeded); Assert.Equal(0, repo.Calls); Assert.Equal(0, uow.Calls); Assert.True(result.Errors.Count >= 3);
    }
    [Fact]
    public async Task Valid_request_is_trimmed_and_committed()
    {
        var repo = new Repository(); var uow = new UnitOfWork { Users = repo };
        var result = await new RegistrationService(uow).RegisterAsync(Valid());
        Assert.True(result.Succeeded); Assert.Equal("jane@example.com", repo.User!.Email); Assert.Equal("Jane", repo.User.FirstName); Assert.Equal(1, uow.Calls); var wallet = ((WalletRepository)uow.Wallets).Added!; Assert.Equal(repo.User.Id, wallet.UserId); Assert.Equal(0m, wallet.AvailableBalance); Assert.Equal(SmartWallet.Domain.Enums.WalletStatus.Active, wallet.Status);
    }
    [Fact]
    public async Task Identity_validation_failure_does_not_commit()
    {
        var repo = new Repository { Errors = ["Weak password"] }; var uow = new UnitOfWork { Users = repo };
        var result = await new RegistrationService(uow).RegisterAsync(Valid());
        Assert.False(result.Succeeded); Assert.Equal(0, uow.Calls);
    }
    [Fact]
    public async Task Duplicate_email_race_is_reported()
    {
        var repo = new Repository { Exists = true }; var uow = new UnitOfWork { Users = repo, Duplicate = true };
        var result = await new RegistrationService(uow).RegisterAsync(Valid());
        Assert.False(result.Succeeded); Assert.Contains("Email is already registered.", result.Errors);
    }
    [Fact]
    public async Task Other_database_errors_are_not_hidden()
    {
        var repo = new Repository(); var uow = new UnitOfWork { Users = repo, Fail = true };
        await Assert.ThrowsAsync<PersistenceException>(() => new RegistrationService(uow).RegisterAsync(Valid()));
    }
    [Fact]
    public async Task Login_requires_active_user_and_correct_password()
    {
        var repo = new Repository { LoginUser = new AppUser { Id = Guid.NewGuid(), IsActive = true, EmailConfirmed = true, SecurityStamp = "test-stamp" }, PasswordValid = true };
        var service = new SmartWallet.Application.Services.LoginService(new UnitOfWork { Users = repo });
        var request = new LoginRequestDto { Email = "user@example.com", Password = "password" };
        Assert.Equal(repo.LoginUser.Id, (await service.LoginAsync(request))!.UserId);
        repo.PasswordValid = false;
        Assert.Null(await service.LoginAsync(request));
        repo.PasswordValid = true;
        repo.LoginUser.IsActive = false;
        Assert.Null(await service.LoginAsync(request));
        repo.LoginUser = null;
        Assert.Null(await service.LoginAsync(request));
    }
}