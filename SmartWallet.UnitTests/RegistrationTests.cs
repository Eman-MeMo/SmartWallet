using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Application.Exceptions;
using SmartWallet.Application.Services;
using SmartWallet.Domain.Entities;
namespace SmartWallet.UnitTests;
public class RegistrationTests
{
    private sealed class Repository : IUserRepository
    {
        public int Calls; public AppUser? User; public AppUser? LoginUser; public bool PasswordValid; public IReadOnlyList<string> Errors = Array.Empty<string>(); public bool Exists;
        public Task<AppUser?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppUser>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppUser>> FindAsync(System.Linq.Expressions.Expression<Func<AppUser, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotSupportedException();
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
    private class CurrencyRepository : IGenericRepository<Currency>
    {
        public Task<IReadOnlyList<Currency>> FindAsync(System.Linq.Expressions.Expression<Func<Currency, bool>> predicate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Currency>>(new[] { new Currency { Id = 1, Code = "EGP", Name = "Egyptian pound" } });
        public Task<Currency?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Currency>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddAsync(Currency entity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddRangeAsync(IEnumerable<Currency> entities, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Update(Currency entity) => throw new NotSupportedException();
        public void Remove(Currency entity) => throw new NotSupportedException();
    }
    private class WalletRepository : IGenericRepository<Wallet>
    {
        public Wallet? Added;
        public Task AddAsync(Wallet entity, CancellationToken cancellationToken = default) { Added = entity; return Task.CompletedTask; }
        public Task<Wallet?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Wallet>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Wallet>> FindAsync(System.Linq.Expressions.Expression<Func<Wallet, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddRangeAsync(IEnumerable<Wallet> entities, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Update(Wallet entity) => throw new NotSupportedException();
        public void Remove(Wallet entity) => throw new NotSupportedException();
    }
    private sealed class UnitOfWork : IUnitOfWork
    {
        public IUserRepository Users { get; set; } = null!;
        public SmartWallet.Application.Abstractions.Repositories.IGenericRepository<SmartWallet.Domain.Entities.Currency> Currencies { get; } = new CurrencyRepository();
        public SmartWallet.Application.Abstractions.Repositories.IGenericRepository<SmartWallet.Domain.Entities.Wallet> Wallets { get; } = new WalletRepository();
        public int Calls; public bool Fail; public bool Duplicate;
        public Task SaveChangesAsync(CancellationToken cancellationToken) { Calls++; if (Duplicate) throw new DuplicateEmailException(new Exception()); if (Fail) throw new PersistenceException(new Exception()); return Task.CompletedTask; }
    }
    private static RegisterRequestDto Valid() => new() { FirstName = " Jane ", LastName = " Doe ", Email = " jane@example.com ", PhoneNumber = " 01234567890 ", Password = "Password1!", ConfirmPassword = "Password1!" };
    [Fact] public async Task Invalid_request_does_not_reach_repository()
    {
        var repo = new Repository(); var uow = new UnitOfWork { Users = repo };
        var request = Valid(); request.FirstName = " "; request.Email = "bad"; request.ConfirmPassword = "different";
        var result = await new RegistrationService(uow).RegisterAsync(request);
        Assert.False(result.Succeeded); Assert.Equal(0, repo.Calls); Assert.Equal(0, uow.Calls); Assert.True(result.Errors.Count >= 3);
    }
    [Fact] public async Task Valid_request_is_trimmed_and_committed()
    {
        var repo = new Repository(); var uow = new UnitOfWork { Users = repo };
        var result = await new RegistrationService(uow).RegisterAsync(Valid());
        Assert.True(result.Succeeded); Assert.Equal("jane@example.com", repo.User!.Email); Assert.Equal("Jane", repo.User.FirstName); Assert.Equal(1, uow.Calls); var wallet = ((WalletRepository)uow.Wallets).Added!; Assert.Equal(repo.User.Id, wallet.UserId); Assert.Equal(0m, wallet.AvailableBalance); Assert.Equal(SmartWallet.Domain.Enums.WalletStatus.Active, wallet.Status);
    }
    [Fact] public async Task Identity_validation_failure_does_not_commit()
    {
        var repo = new Repository { Errors = ["Weak password"] }; var uow = new UnitOfWork { Users = repo };
        var result = await new RegistrationService(uow).RegisterAsync(Valid());
        Assert.False(result.Succeeded); Assert.Equal(0, uow.Calls);
    }
    [Fact] public async Task Duplicate_email_race_is_reported()
    {
        var repo = new Repository { Exists = true }; var uow = new UnitOfWork { Users = repo, Duplicate = true };
        var result = await new RegistrationService(uow).RegisterAsync(Valid());
        Assert.False(result.Succeeded); Assert.Contains("Email is already registered.", result.Errors);
    }
    [Fact] public async Task Other_database_errors_are_not_hidden()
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















