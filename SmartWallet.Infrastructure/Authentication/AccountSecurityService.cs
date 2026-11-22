using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.Infrastructure.Authentication;

public class AccountSecurityService : IAccountSecurityService
{
    private readonly UserManager<AppUser> _users;
    private readonly SmartWalletContext _context;
    private readonly IEmailSender _emailSender;

    public AccountSecurityService(UserManager<AppUser> users, SmartWalletContext context, IEmailSender emailSender)
    {
        _users = users;
        _context = context;
        _emailSender = emailSender;
    }

    public async Task SendPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        var user = await _users.FindByEmailAsync(email.Trim());
        if (user == null || !user.IsActive || !user.EmailConfirmed || user.Email == null) return;

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var safeToken = WebUtility.HtmlEncode(encodedToken);
        var text = $"Use this password reset token in Smart Wallet: {encodedToken}. It expires in 30 minutes. If you didn't request it, ignore this email.";
        var html = $"<p>Hi {WebUtility.HtmlEncode(user.FirstName)},</p><p>Use this token to reset your Smart Wallet password:</p><p><strong>{safeToken}</strong></p><p>It expires in 30 minutes. If you didn't request it, ignore this email.</p>";
        await _emailSender.SendAsync(user.Email, "Smart Wallet password reset", text, html, cancellationToken);
    }

    public async Task<bool> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token) || token.Length > 4096 || string.IsNullOrEmpty(newPassword)) return false;
        var user = await _users.FindByEmailAsync(email.Trim());
        if (user == null || !user.IsActive || !user.EmailConfirmed) return false;
        string decoded;
        try { decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return false; }
        var result = await _users.ResetPasswordAsync(user, decoded, newPassword);
        if (!result.Succeeded) return false;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException) { return false; }
    }

    public async Task<bool> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
            return false;

        var user = await _users.FindByIdAsync(userId.ToString());
        if (user == null || !user.IsActive || !user.EmailConfirmed)
            return false;

        var result = await _users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
            return false;

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public async Task<string?> GetSecurityStampHashAsync(Guid userId, CancellationToken cancellationToken)
    {
        var stamp = await _context.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.IsActive && user.EmailConfirmed)
            .Select(user => user.SecurityStamp).SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrEmpty(stamp)) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)));
    }

    public async Task<bool> RevokeAllSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user == null || !user.IsActive || !user.EmailConfirmed) return false;
        var result = await _users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) return false;
        try { await _context.SaveChangesAsync(cancellationToken); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
    }
}
