using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;
using SmartWallet.Infrastructure.Repositories;
using SmartWallet.Application.Abstractions.Repositories;
namespace SmartWallet.IntegrationTests;
public class GenericRepositoryTests
{
    private sealed class UnusedUsers : IUserRepository
    {
        public Task<AppUser?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppUser>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppUser>> FindAsync(System.Linq.Expressions.Expression<Func<AppUser, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddAsync(AppUser user, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddRangeAsync(IEnumerable<AppUser> users, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Update(AppUser user) => throw new NotSupportedException();
        public void Remove(AppUser user) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> AddAsync(AppUser user, string password, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AppUser?> GetByEmailAsync(string email, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> CheckPasswordAsync(AppUser user, string password, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
        public Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
    [Fact]
    public async Task Changes_are_persisted_only_when_unit_of_work_saves()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SmartWalletContext>().UseSqlite(connection).Options;
        await using var context = new SmartWalletContext(options);
        await context.Database.EnsureCreatedAsync();
        Assert.Throws<InvalidOperationException>(() => new GenericRepository<AppUser>(context));
        var unitOfWork = new UnitOfWork(context, new UnusedUsers(), new GenericRepository<Currency>(context), new GenericRepository<Wallet>(context));
        var currencies = unitOfWork.Currencies;
        Assert.Same(currencies, unitOfWork.Currencies);

        var currency = new Currency { Code = "EGP", Name = "Egyptian pound" };
        await currencies.AddAsync(currency);
        await using var observer = new SmartWalletContext(options);
        Assert.Equal(0, await observer.Currency.CountAsync());
        await unitOfWork.SaveChangesAsync();
        Assert.Equal(1, await observer.Currency.CountAsync());
        var found = await currencies.FindAsync(c => c.Code == "EGP");
        Assert.Single(found);
        Assert.Equal("Egyptian pound", found[0].Name);
        Assert.Same(currency, await currencies.GetByIdAsync(currency.Id));
        currencies.Remove(currency);
        await unitOfWork.SaveChangesAsync();
        Assert.Equal(0, await observer.Currency.CountAsync());
    }
}









