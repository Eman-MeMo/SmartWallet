using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;
using SmartWallet.Infrastructure.Email;
namespace SmartWallet.Infrastructure.Verification;

public class EmailVerificationService : IEmailVerificationService
{
    private readonly SmartWalletContext _context;
    private readonly UserManager<AppUser> _users;
    private readonly IEmailSender _emailSender;
    private readonly IDataProtector _protector;

    public EmailVerificationService(SmartWalletContext context, UserManager<AppUser> users,
        IEmailSender emailSender, IDataProtectionProvider dataProtection)
    {
        _context = context;
        _users = users;
        _emailSender = emailSender;
        _protector = dataProtection.CreateProtector("SmartWallet.EmailVerification.v1");
    }

    public async Task SendAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        var user = await _users.FindByEmailAsync(email.Trim());
        if (user == null || user.EmailConfirmed || !user.IsActive || user.Email == null) return;
        var now = DateTime.UtcNow;
        var challenge = await _context.Set<EmailVerification>()
            .SingleOrDefaultAsync(x => x.UserId == user.Id, cancellationToken);
        if (challenge != null && (challenge.LastSentAt > now.AddMinutes(-1) ||
            (challenge.FailedAttempts >= 5 && challenge.ExpiresAt > now))) return;

        var code = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");
        if (challenge == null)
        {
            challenge = new EmailVerification { UserId = user.Id };
            _context.Add(challenge);
        }
        else if (challenge.ExpiresAt <= now) challenge.FailedAttempts = 0;
        challenge.ProtectedCode = _protector.Protect(code);
        challenge.ExpiresAt = now.AddMinutes(10);
        challenge.LastSentAt = now;
        challenge.Version = Guid.NewGuid();
        try { await _context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return; }
        await _emailSender.SendAsync(user.Email, "Smart Wallet email verification",
            $"Hi {user.FirstName}, your Smart Wallet verification code is: {code}. It expires in 10 minutes. Do not share this code. If you did not request it, ignore this email.",
            VerificationEmailTemplate.CreateHtml(user.FirstName, code), cancellationToken);
    }

    public async Task<bool> VerifyAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(code) ||
            code.Length != 6 || !code.All(c => c >= '0' && c <= '9')) return false;
        var user = await _users.FindByEmailAsync(email.Trim());
        if (user == null || user.EmailConfirmed || !user.IsActive) return false;
        var challenge = await _context.Set<EmailVerification>()
            .SingleOrDefaultAsync(x => x.UserId == user.Id, cancellationToken);
        if (challenge == null || challenge.ExpiresAt <= DateTime.UtcNow || challenge.FailedAttempts >= 5) return false;
        bool matches;
        try
        {
            var storedCode = _protector.Unprotect(challenge.ProtectedCode);
            matches = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(storedCode));
        }
        catch (CryptographicException) { return false; }
        challenge.Version = Guid.NewGuid();
        if (matches)
        {
            user.EmailConfirmed = true;
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
            _context.Remove(challenge);
        }
        else challenge.FailedAttempts++;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return matches;
        }
        catch (DbUpdateConcurrencyException) { return false; }
    }
}

