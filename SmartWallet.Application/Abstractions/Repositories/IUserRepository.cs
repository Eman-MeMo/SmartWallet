using SmartWallet.Domain.Entities;
namespace SmartWallet.Application.Abstractions.Repositories;
public interface IUserRepository
{
    Task<IReadOnlyList<string>> AddAsync(AppUser user, string password, CancellationToken cancellationToken);
    Task<AppUser?> GetByEmailAsync(string email, CancellationToken cancellationToken);
    Task<bool> CheckPasswordAsync(AppUser user, string password, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken);
}



