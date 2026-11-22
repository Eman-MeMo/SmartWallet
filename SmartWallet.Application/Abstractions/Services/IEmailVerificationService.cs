namespace SmartWallet.Application.Abstractions.Services;
public interface IEmailVerificationService
{
    Task SendAsync(string email, CancellationToken cancellationToken = default);
    Task<bool> VerifyAsync(string email, string code, CancellationToken cancellationToken = default);
}
