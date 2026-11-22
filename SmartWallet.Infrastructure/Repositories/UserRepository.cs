using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.Infrastructure.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly UserManager<AppUser> _userManager;
    private readonly SmartWalletContext _context;

    public UserRepository(UserManager<AppUser> userManager, SmartWalletContext context)
    {
        _userManager = userManager;
        _context = context;
    }

    public async Task<IReadOnlyList<string>> AddAsync(
        AppUser user,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await _userManager.CreateAsync(user, password);
        return result.Errors.Select(error => error.Description).ToArray();
    }

    public async Task<AppUser?> GetByEmailAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _userManager.FindByEmailAsync(email);
    }

    public async Task<bool> CheckPasswordAsync(AppUser user, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _userManager.CheckPasswordAsync(user, password);
    }
    public Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _context.Users.AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken);
    }
}
