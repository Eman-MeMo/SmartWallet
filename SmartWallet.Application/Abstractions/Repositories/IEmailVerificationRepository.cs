using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Abstractions.Repositories;

public interface IEmailVerificationRepository
{
    Task<AppUser?> FindUserAsync(string email, CancellationToken cancellationToken);
    Task<EmailVerification?> FindChallengeAsync(Guid userId, CancellationToken cancellationToken);
    void AddChallenge(EmailVerification challenge);
    void RemoveChallenge(EmailVerification challenge);
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}
