using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.Infrastructure.Repositories;

public class EmailVerificationRepository : IEmailVerificationRepository
{
    private readonly UserManager<AppUser> _users;
    private readonly SmartWalletContext _context;

    public EmailVerificationRepository(UserManager<AppUser> users, SmartWalletContext context)
    {
        _users = users;
        _context = context;
    }

    public async Task<AppUser?> FindUserAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _users.FindByEmailAsync(email);
    }

    public Task<EmailVerification?> FindChallengeAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _context.Set<EmailVerification>().SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
    }

    public void AddChallenge(EmailVerification challenge) => _context.Add(challenge);
    public void RemoveChallenge(EmailVerification challenge) => _context.Remove(challenge);

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try { await _context.SaveChangesAsync(cancellationToken); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
    }
}
