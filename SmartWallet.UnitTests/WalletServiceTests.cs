using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.Exceptions;
using SmartWallet.Application.Services;
using SmartWallet.Domain;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Domain.Exceptions;
using SmartWallet.UnitTests.TestDoubles;

namespace SmartWallet.UnitTests;

public class WalletServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>A service wired to an in-memory database that holds one wallet owned by the current user.</summary>
    private sealed class Setup
    {
        public FakeCurrentUser User { get; } = new();
        public FakeUnitOfWork Uow { get; } = new();
        public Wallet WalletEntity { get; }
        public WalletService Service { get; }

        public Setup(decimal balance = 100m, WalletStatus status = WalletStatus.Active)
        {
            WalletEntity = new Wallet
            {
                Id = 7,
                UserId = User.UserId,
                AvailableBalance = balance,
                Status = status,
                UpdatedAt = Now,
                CurrencyId = 1,
                Currency = new Currency { Id = 1, Code = "EGP", Name = "Egyptian Pound" }
            };
            Uow.WalletRepository.Stored = WalletEntity;
            Service = new WalletService(Uow, User, new FixedTimeProvider(Now));
        }
    }

    private static DepositRequestDto Dep(decimal amount, string? description = null)
        => new() { Amount = amount, Description = description };

    // ---------------------------------------------------------------- Get wallet

    [Fact]
    public async Task Returns_the_current_users_wallet()
    {
        var setup = new Setup(150.25m);

        var dto = await setup.Service.GetMyWalletAsync();

        Assert.Equal(150.25m, dto.AvailableBalance);
        Assert.Equal("EGP", dto.CurrencyCode);
        Assert.Equal("Active", dto.Status);
        Assert.Equal(Now, dto.UpdatedAt);
    }

    [Fact]
    public async Task Throws_not_found_when_the_user_has_no_wallet()
    {
        var setup = new Setup();
        setup.Uow.WalletRepository.Stored = null;

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.Service.GetMyWalletAsync());
    }

    [Fact]
    public async Task Never_returns_a_wallet_that_belongs_to_someone_else()
    {
        var setup = new Setup();
        setup.WalletEntity.UserId = Guid.NewGuid();

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.Service.GetMyWalletAsync());
    }

    [Fact]
    public async Task Frozen_wallet_is_still_readable()
    {
        var setup = new Setup(status: WalletStatus.Frozen);

        var dto = await setup.Service.GetMyWalletAsync();

        Assert.Equal("Frozen", dto.Status);
    }

    // ---------------------------------------------------------------- Deposit

    [Fact]
    public async Task Deposit_credits_the_wallet_and_records_transaction_and_ledger_entry()
    {
        var setup = new Setup(100m);

        var outcome = await setup.Service.DepositAsync(Dep(25.50m, "  Salary  "), "key-1");

        Assert.False(outcome.Replayed);
        Assert.Equal(125.50m, setup.WalletEntity.AvailableBalance);

        var transaction = Assert.Single(setup.Uow.TransactionRepository.Items);
        Assert.Equal(TransactionType.Deposit, transaction.Type);
        Assert.Equal(TransacStatus.Completed, transaction.Status);
        Assert.Equal(25.50m, transaction.Amount);
        Assert.Equal("Salary", transaction.Description);
        Assert.Equal("key-1", transaction.IdempotencyKey);
        Assert.Equal(64, transaction.RequestHash.Length);
        Assert.Equal(setup.User.UserId, transaction.InitiatedByUserId);
        Assert.Equal(7, transaction.DestinationWalletId);
        Assert.Null(transaction.SourceWalletId);
        Assert.Equal(Now, transaction.CreatedAt);
        Assert.StartsWith("TXN-20261128-", transaction.ReferenceNumber);

        var entry = Assert.Single(setup.Uow.LedgerRepository.Items);
        Assert.Equal(LedgerEntryDirection.Credit, entry.Direction);
        Assert.Equal(25.50m, entry.Amount);
        Assert.Equal(125.50m, entry.BalanceAfter);
        Assert.Same(transaction, entry.Transaction);

        Assert.Equal(transaction.ReferenceNumber, outcome.Value.ReferenceNumber);
        Assert.Equal("Deposit", outcome.Value.Type);
        Assert.Equal("EGP", outcome.Value.CurrencyCode);
        Assert.Equal(125.50m, outcome.Value.BalanceAfter);
    }

    [Fact]
    public async Task Repeating_the_same_request_replays_the_result_without_depositing_again()
    {
        var setup = new Setup(100m);

        var first = await setup.Service.DepositAsync(Dep(10m), "same-key");
        var second = await setup.Service.DepositAsync(Dep(10.00m), "same-key"); // 10 and 10.00 are the same request

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal(first.Value.ReferenceNumber, second.Value.ReferenceNumber);
        Assert.Equal(110m, second.Value.BalanceAfter);
        Assert.Equal(110m, setup.WalletEntity.AvailableBalance);
        Assert.Single(setup.Uow.TransactionRepository.Items);
        Assert.Single(setup.Uow.LedgerRepository.Items);
    }

    [Fact]
    public async Task Idempotency_key_is_trimmed()
    {
        var setup = new Setup();

        await setup.Service.DepositAsync(Dep(10m), " k1 ");
        var second = await setup.Service.DepositAsync(Dep(10m), "k1");

        Assert.True(second.Replayed);
        Assert.Single(setup.Uow.TransactionRepository.Items);
    }

    [Fact]
    public async Task Same_key_with_a_different_amount_is_a_conflict()
    {
        var setup = new Setup(100m);
        await setup.Service.DepositAsync(Dep(10m), "same-key");

        await Assert.ThrowsAsync<IdempotencyConflictException>(() => setup.Service.DepositAsync(Dep(20m), "same-key"));

        Assert.Equal(110m, setup.WalletEntity.AvailableBalance);
        Assert.Single(setup.Uow.TransactionRepository.Items);
    }

    [Fact]
    public async Task Same_key_with_a_different_description_is_a_conflict()
    {
        var setup = new Setup();
        await setup.Service.DepositAsync(Dep(10m, "salary"), "same-key");

        await Assert.ThrowsAsync<IdempotencyConflictException>(() => setup.Service.DepositAsync(Dep(10m, "gift"), "same-key"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    public async Task Invalid_amounts_are_rejected_and_nothing_is_recorded(string raw)
    {
        var setup = new Setup(100m);
        var amount = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);

        await Assert.ThrowsAsync<InvalidAmountException>(() => setup.Service.DepositAsync(Dep(amount), "k"));

        Assert.Equal(100m, setup.WalletEntity.AvailableBalance);
        Assert.Empty(setup.Uow.TransactionRepository.Items);
        Assert.Empty(setup.Uow.LedgerRepository.Items);
    }

    [Fact]
    public async Task Amount_above_the_maximum_is_rejected_but_the_maximum_itself_is_allowed()
    {
        var setup = new Setup(0m);

        await Assert.ThrowsAsync<InvalidAmountException>(
            () => setup.Service.DepositAsync(Dep(MoneyRules.MaxAmountPerOperation + 0.01m), "k1"));
        var allowed = await setup.Service.DepositAsync(Dep(MoneyRules.MaxAmountPerOperation), "k2");

        Assert.Equal(MoneyRules.MaxAmountPerOperation, allowed.Value.BalanceAfter);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has space")]
    [InlineData("a/b")]
    public async Task Missing_or_malformed_idempotency_key_is_rejected(string? key)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(() => setup.Service.DepositAsync(Dep(10m), key));

        Assert.Empty(setup.Uow.TransactionRepository.Items);
    }

    [Fact]
    public async Task Idempotency_key_longer_than_100_characters_is_rejected()
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(() => setup.Service.DepositAsync(Dep(10m), new string('a', 101)));
    }

    [Fact]
    public async Task Description_longer_than_250_characters_is_rejected()
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(() => setup.Service.DepositAsync(Dep(10m, new string('x', 251)), "k"));
    }

    [Fact]
    public async Task Blank_description_is_stored_as_null()
    {
        var setup = new Setup();

        await setup.Service.DepositAsync(Dep(10m, "   "), "k");

        Assert.Null(Assert.Single(setup.Uow.TransactionRepository.Items).Description);
    }

    [Theory]
    [InlineData(WalletStatus.Frozen)]
    [InlineData(WalletStatus.Suspended)]
    [InlineData(WalletStatus.Closed)]
    public async Task Deposit_into_a_non_active_wallet_is_rejected_and_nothing_is_recorded(WalletStatus status)
    {
        var setup = new Setup(100m, status);

        await Assert.ThrowsAsync<WalletNotActiveException>(() => setup.Service.DepositAsync(Dep(10m), "k"));

        Assert.Equal(100m, setup.WalletEntity.AvailableBalance);
        Assert.Empty(setup.Uow.TransactionRepository.Items);
        Assert.Empty(setup.Uow.LedgerRepository.Items);
    }

    [Fact]
    public async Task Deposit_without_a_wallet_throws_not_found()
    {
        var setup = new Setup();
        setup.Uow.WalletRepository.Stored = null;

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.Service.DepositAsync(Dep(10m), "k"));
    }
}