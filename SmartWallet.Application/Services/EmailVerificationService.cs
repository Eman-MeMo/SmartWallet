using System.Security.Cryptography;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Services;

public class EmailVerificationService : IEmailVerificationService
{
    private readonly IEmailVerificationRepository _repository;
    private readonly IEmailSender _emailSender;
    private readonly IVerificationCodeProtector _protector;
    private readonly IVerificationEmailTemplate _template;

    public EmailVerificationService(IEmailVerificationRepository repository, IEmailSender emailSender,
        IVerificationCodeProtector protector, IVerificationEmailTemplate template)
    {
        _repository = repository;
        _emailSender = emailSender;
        _protector = protector;
        _template = template;
    }

    public async Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        var user = await _repository.FindUserAsync(email.Trim(), cancellationToken);
        if (user == null || user.EmailConfirmed || !user.IsActive || user.Email == null) return;

        var now = DateTime.UtcNow;
        var challenge = await _repository.FindChallengeAsync(user.Id, cancellationToken);
        if (challenge != null && (challenge.LastSentAt > now.AddMinutes(-1) ||
            (challenge.FailedAttempts >= 5 && challenge.ExpiresAt > now))) return;

        var code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");
        if (challenge == null)
        {
            challenge = new EmailVerification { UserId = user.Id };
            _repository.AddChallenge(challenge);
        }
        else if (challenge.ExpiresAt <= now) challenge.FailedAttempts = 0;

        challenge.ProtectedCode = _protector.Protect(code);
        challenge.ExpiresAt = now.AddMinutes(10);
        challenge.LastSentAt = now;
        challenge.Version = Guid.NewGuid();

        if (!await _repository.SaveAsync(cancellationToken)) return;
        await _emailSender.SendAsync(user.Email, "Smart Wallet email verification",
            $"Hi {user.FirstName}, your Smart Wallet verification code is: {code}. It expires in 10 minutes. Do not share this code. If you did not request it, ignore this email.",
            _template.CreateHtml(user.FirstName, code), cancellationToken);
    }

    public async Task<bool> VerifyAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(code) ||
            code.Length != 6 || !code.All(c => c >= '0' && c <= '9')) return false;

        var user = await _repository.FindUserAsync(email.Trim(), cancellationToken);
        if (user == null || user.EmailConfirmed || !user.IsActive) return false;
        var challenge = await _repository.FindChallengeAsync(user.Id, cancellationToken);
        if (challenge == null || challenge.ExpiresAt <= DateTime.UtcNow || challenge.FailedAttempts >= 5) return false;

        var matches = _protector.Matches(challenge.ProtectedCode, code);
        challenge.Version = Guid.NewGuid();
        if (matches)
        {
            user.EmailConfirmed = true;
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
            _repository.RemoveChallenge(challenge);
        }
        else challenge.FailedAttempts++;

        return await _repository.SaveAsync(cancellationToken) && matches;
    }
}
