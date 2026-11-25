using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.Services;
using SmartWallet.Domain.Entities;

namespace SmartWallet.UnitTests;

public class EmailVerificationServiceTests
{
    private class Repository : IEmailVerificationRepository
    {
        public AppUser? User;
        public EmailVerification? Challenge;
        public int Saves;
        public Task<AppUser?> FindUserAsync(string email, CancellationToken token) => Task.FromResult(User);
        public Task<EmailVerification?> FindChallengeAsync(Guid userId, CancellationToken token) => Task.FromResult(Challenge);
        public void AddChallenge(EmailVerification challenge) => Challenge = challenge;
        public void RemoveChallenge(EmailVerification challenge) => Challenge = null;
        public Task<bool> SaveAsync(CancellationToken token) { Saves++; return Task.FromResult(true); }
    }

    private class Sender : IEmailSender
    {
        public int Calls;
        public Task SendAsync(string recipient, string subject, string textBody, string htmlBody, CancellationToken token = default)
        { Calls++; return Task.CompletedTask; }
    }

    private class Protector : IVerificationCodeProtector
    {
        public string Protect(string code) => code;
        public bool Matches(string protectedCode, string code) => protectedCode == code;
    }

    private class Template : IVerificationEmailTemplate
    {
        public string CreateHtml(string firstName, string code) => code;
    }

    private static EmailVerificationService Service(Repository repository, Sender sender) =>
        new(repository, sender, new Protector(), new Template());

    [Fact]
    public async Task Confirmed_user_does_not_receive_a_new_code()
    {
        var repository = new Repository { User = new AppUser { Id = Guid.NewGuid(), Email = "user@example.com", IsActive = true, EmailConfirmed = true } };
        var sender = new Sender();
        await Service(repository, sender).SendAsync("user@example.com");
        Assert.Equal(0, sender.Calls);
        Assert.Equal(0, repository.Saves);
    }

    [Fact]
    public async Task Incorrect_code_increments_attempt_count()
    {
        var user = new AppUser { Id = Guid.NewGuid(), IsActive = true };
        var repository = new Repository { User = user, Challenge = new EmailVerification
        { UserId = user.Id, ProtectedCode = "123456", ExpiresAt = DateTime.UtcNow.AddMinutes(5) } };
        var result = await Service(repository, new Sender()).VerifyAsync("user@example.com", "654321");
        Assert.False(result);
        Assert.Equal(1, repository.Challenge!.FailedAttempts);
        Assert.False(user.EmailConfirmed);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task Valid_code_confirms_user_and_consumes_challenge()
    {
        var user = new AppUser { Id = Guid.NewGuid(), IsActive = true };
        var repository = new Repository { User = user, Challenge = new EmailVerification
        { UserId = user.Id, ProtectedCode = "123456", ExpiresAt = DateTime.UtcNow.AddMinutes(5) } };
        var result = await Service(repository, new Sender()).VerifyAsync("user@example.com", "123456");
        Assert.True(result);
        Assert.True(user.EmailConfirmed);
        Assert.Null(repository.Challenge);
        Assert.Equal(1, repository.Saves);
    }

    [Fact]
    public async Task Expired_or_locked_challenge_cannot_be_used()
    {
        var user = new AppUser { Id = Guid.NewGuid(), IsActive = true };
        var challenge = new EmailVerification { UserId = user.Id, ProtectedCode = "123456", ExpiresAt = DateTime.UtcNow.AddMinutes(-1) };
        var repository = new Repository { User = user, Challenge = challenge };
        var service = Service(repository, new Sender());
        Assert.False(await service.VerifyAsync("user@example.com", "123456"));
        challenge.ExpiresAt = DateTime.UtcNow.AddMinutes(5);
        challenge.FailedAttempts = 5;
        Assert.False(await service.VerifyAsync("user@example.com", "123456"));
        Assert.Equal(0, repository.Saves);
    }
}
