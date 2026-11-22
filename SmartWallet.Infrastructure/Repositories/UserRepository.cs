using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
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
        if (!result.Succeeded)
            return result.Errors.Select(error => error.Description).ToArray();

        var userRole = await _context.Roles.AsNoTracking()
            .SingleOrDefaultAsync(role => role.NormalizedName == UserRoles.User.ToUpperInvariant(), cancellationToken)
            ?? throw new InvalidOperationException("Default User role is not configured.");
        _context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = userRole.Id });
        return Array.Empty<string>();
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
    public async Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await (from userRole in _context.UserRoles.AsNoTracking()
                      join role in _context.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                      where userRole.UserId == userId && role.Name != null
                      select role.Name!).ToListAsync(cancellationToken);
    }
    public Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _context.Users.AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.IsActive && user.EmailConfirmed, cancellationToken);
    }
}



