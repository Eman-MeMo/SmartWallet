using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Abstractions.Repositories;

public interface IIdentityAccountRepository
{
    Task<AppUser?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<AppUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);
    Task<string> GeneratePasswordResetTokenAsync(AppUser user);
    Task<bool> ResetPasswordAsync(AppUser user, string token, string newPassword);
    Task<bool> ChangePasswordAsync(AppUser user, string currentPassword, string newPassword);
    Task<string?> GetActiveSecurityStampAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> UpdateSecurityStampAsync(AppUser user);
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}
