namespace SmartWallet.Application.Abstractions.Services;

public interface IAccountSecurityService
{
    Task SendPasswordResetAsync(string email, CancellationToken cancellationToken);
    Task<bool> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken);
    Task<bool> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
    Task<string?> GetSecurityStampHashAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> RevokeAllSessionsAsync(Guid userId, CancellationToken cancellationToken);
}
