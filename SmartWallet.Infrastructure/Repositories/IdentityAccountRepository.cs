using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using System.Text;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.Infrastructure.Repositories;

public class IdentityAccountRepository : IIdentityAccountRepository
{
    private readonly UserManager<AppUser> _users;
    private readonly SmartWalletContext _context;

    public IdentityAccountRepository(UserManager<AppUser> users, SmartWalletContext context)
    {
        _users = users;
        _context = context;
    }

    public async Task<AppUser?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _users.FindByEmailAsync(email);
    }

    public async Task<AppUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _users.FindByIdAsync(userId.ToString());
    }

    public async Task<string> GeneratePasswordResetTokenAsync(AppUser user)
    {
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
    }

    public async Task<bool> ResetPasswordAsync(AppUser user, string token, string newPassword)
    {
        string decoded;
        try { decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return false; }
        return (await _users.ResetPasswordAsync(user, decoded, newPassword)).Succeeded;
    }

    public async Task<bool> ChangePasswordAsync(AppUser user, string currentPassword, string newPassword)
    {
        return (await _users.ChangePasswordAsync(user, currentPassword, newPassword)).Succeeded;
    }

    public Task<string?> GetActiveSecurityStampAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _context.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.IsActive && user.EmailConfirmed)
            .Select(user => user.SecurityStamp).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> UpdateSecurityStampAsync(AppUser user)
    {
        return (await _users.UpdateSecurityStampAsync(user)).Succeeded;
    }

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try { await _context.SaveChangesAsync(cancellationToken); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
    }
}
