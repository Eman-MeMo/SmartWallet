using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.Services;
using SmartWallet.Domain.Entities;

namespace SmartWallet.UnitTests;

public class AccountSecurityServiceTests
{
    private class Accounts : IIdentityAccountRepository
    {
        public AppUser? User;
        public bool PasswordChangeSucceeds;
        public int SaveCount;
        public Task<AppUser?> FindByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult(User);
        public Task<AppUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(User);
        public Task<string> GeneratePasswordResetTokenAsync(AppUser user) => Task.FromResult("token");
        public Task<bool> ResetPasswordAsync(AppUser user, string token, string newPassword) => Task.FromResult(false);
        public Task<bool> ChangePasswordAsync(AppUser user, string currentPassword, string newPassword) => Task.FromResult(PasswordChangeSucceeds);
        public Task<string?> GetActiveSecurityStampAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
        public Task<bool> UpdateSecurityStampAsync(AppUser user) => Task.FromResult(false);
        public Task<bool> SaveAsync(CancellationToken cancellationToken) { SaveCount++; return Task.FromResult(true); }
    }

    private class Sender : IEmailSender
    {
        public int Calls;
        public Task SendAsync(string recipient, string subject, string textBody, string htmlBody, CancellationToken cancellationToken = default)
        { Calls++; return Task.CompletedTask; }
    }

    [Fact]
    public async Task Unconfirmed_user_does_not_receive_reset_email()
    {
        var accounts = new Accounts { User = new AppUser { IsActive = true, EmailConfirmed = false, Email = "user@example.com" } };
        var sender = new Sender();
        await new AccountSecurityService(accounts, sender).SendPasswordResetAsync("user@example.com", default);
        Assert.Equal(0, sender.Calls);
    }

    [Fact]
    public async Task Failed_password_change_does_not_commit()
    {
        var accounts = new Accounts { User = new AppUser { Id = Guid.NewGuid(), IsActive = true, EmailConfirmed = true } };
        var result = await new AccountSecurityService(accounts, new Sender()).ChangePasswordAsync(accounts.User.Id, "wrong", "NewPassword1!", default);
        Assert.False(result);
        Assert.Equal(0, accounts.SaveCount);
    }

    [Fact]
    public async Task Successful_password_change_commits()
    {
        var accounts = new Accounts { User = new AppUser { Id = Guid.NewGuid(), IsActive = true, EmailConfirmed = true }, PasswordChangeSucceeds = true };
        var result = await new AccountSecurityService(accounts, new Sender()).ChangePasswordAsync(accounts.User.Id, "Current1!", "NewPassword1!", default);
        Assert.True(result);
        Assert.Equal(1, accounts.SaveCount);
    }
}
