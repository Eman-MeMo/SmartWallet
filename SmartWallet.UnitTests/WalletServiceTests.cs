using SmartWallet.Application.Exceptions;
using SmartWallet.Application.Services;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.UnitTests.TestDoubles;

namespace SmartWallet.UnitTests;

public class WalletServiceTests
{
    private static readonly DateTime Updated = new(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);

    private static Wallet WalletOf(Guid userId, decimal balance = 150.25m, WalletStatus status = WalletStatus.Active)
        => new()
        {
            Id = 7,
            UserId = userId,
            AvailableBalance = balance,
            Status = status,
            UpdatedAt = Updated,
            Currency = new Currency { Id = 1, Code = "EGP", Name = "Egyptian Pound" }
        };

    [Fact]
    public async Task Returns_the_current_users_wallet()
    {
        var user = new FakeCurrentUser();
        var uow = new FakeUnitOfWork();
        uow.WalletRepository.Stored = WalletOf(user.UserId);

        var dto = await new WalletService(uow, user).GetMyWalletAsync();

        Assert.Equal(150.25m, dto.AvailableBalance);
        Assert.Equal("EGP", dto.CurrencyCode);
        Assert.Equal("Active", dto.Status);
        Assert.Equal(Updated, dto.UpdatedAt);
    }

    [Fact]
    public async Task Throws_not_found_when_the_user_has_no_wallet()
    {
        var uow = new FakeUnitOfWork();

        await Assert.ThrowsAsync<WalletNotFoundException>(
            () => new WalletService(uow, new FakeCurrentUser()).GetMyWalletAsync());
    }

    [Fact]
    public async Task Never_returns_a_wallet_that_belongs_to_someone_else()
    {
        var uow = new FakeUnitOfWork();
        uow.WalletRepository.Stored = WalletOf(Guid.NewGuid()); // another user's wallet

        await Assert.ThrowsAsync<WalletNotFoundException>(
            () => new WalletService(uow, new FakeCurrentUser()).GetMyWalletAsync());
    }

    [Fact]
    public async Task Frozen_wallet_is_still_readable()
    {
        var user = new FakeCurrentUser();
        var uow = new FakeUnitOfWork();
        uow.WalletRepository.Stored = WalletOf(user.UserId, status: WalletStatus.Frozen);

        var dto = await new WalletService(uow, user).GetMyWalletAsync();

        Assert.Equal("Frozen", dto.Status);
    }
}