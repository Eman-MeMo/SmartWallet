using System.Net;
using System.Security.Cryptography;
using System.Text;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Services;

public class AccountSecurityService : IAccountSecurityService
{
    private readonly IIdentityAccountRepository _accounts;
    private readonly IEmailSender _emailSender;

    public AccountSecurityService(IIdentityAccountRepository accounts, IEmailSender emailSender)
    {
        _accounts = accounts;
        _emailSender = emailSender;
    }

    public async Task SendPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        var user = await _accounts.FindByEmailAsync(email.Trim(), cancellationToken);
        if (!IsEligible(user) || user!.Email == null) return;

        var token = await _accounts.GeneratePasswordResetTokenAsync(user);
        var safeToken = WebUtility.HtmlEncode(token);
        var text = $"Use this password reset token in Smart Wallet: {token}. It expires in 30 minutes. If you didn't request it, ignore this email.";
        var html = $"<p>Hi {WebUtility.HtmlEncode(user.FirstName)},</p><p>Use this token to reset your Smart Wallet password:</p><p><strong>{safeToken}</strong></p><p>It expires in 30 minutes. If you didn't request it, ignore this email.</p>";
        await _emailSender.SendAsync(user.Email, "Smart Wallet password reset", text, html, cancellationToken);
    }

    public async Task<bool> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token) || token.Length > 4096 || string.IsNullOrEmpty(newPassword)) return false;
        var user = await _accounts.FindByEmailAsync(email.Trim(), cancellationToken);
        if (!IsEligible(user)) return false;
        if (!await _accounts.ResetPasswordAsync(user!, token, newPassword)) return false;
        return await _accounts.SaveAsync(cancellationToken);
    }

    public async Task<bool> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword)) return false;
        var user = await _accounts.FindByIdAsync(userId, cancellationToken);
        if (!IsEligible(user)) return false;
        if (!await _accounts.ChangePasswordAsync(user!, currentPassword, newPassword)) return false;
        return await _accounts.SaveAsync(cancellationToken);
    }

    public async Task<string?> GetSecurityStampHashAsync(Guid userId, CancellationToken cancellationToken)
    {
        var stamp = await _accounts.GetActiveSecurityStampAsync(userId, cancellationToken);
        if (string.IsNullOrEmpty(stamp)) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)));
    }

    public async Task<bool> RevokeAllSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _accounts.FindByIdAsync(userId, cancellationToken);
        if (!IsEligible(user)) return false;
        if (!await _accounts.UpdateSecurityStampAsync(user!)) return false;
        return await _accounts.SaveAsync(cancellationToken);
    }

    private static bool IsEligible(AppUser? user) => user != null && user.IsActive && user.EmailConfirmed;
}
