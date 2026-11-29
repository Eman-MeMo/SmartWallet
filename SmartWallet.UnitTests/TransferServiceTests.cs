using System.Globalization;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.Exceptions;
using SmartWallet.Application.Services;
using SmartWallet.Domain;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Domain.Exceptions;
using SmartWallet.UnitTests.TestDoubles;

namespace SmartWallet.UnitTests;

public class TransferServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>Alice (the current user) and Bob, each with a wallet, in an in-memory database.</summary>
    private sealed class Setup
    {
        public FakeCurrentUser Current { get; } = new();
        public FakeUnitOfWork Uow { get; } = new();
        public AppUser AliceUser { get; }
        public AppUser BobUser { get; }
        public Wallet AliceWallet { get; }
        public Wallet BobWallet { get; }
        public TransferService Service { get; }

        public Setup(
            decimal aliceBalance = 100m,
            decimal bobBalance = 50m,
            WalletStatus aliceStatus = WalletStatus.Active,
            WalletStatus bobStatus = WalletStatus.Active,
            int aliceWalletId = 7,
            int bobWalletId = 8,
            int bobCurrencyId = 1)
        {
            AliceUser = new AppUser { Id = Current.UserId, Email = "alice@example.com", UserName = "alice@example.com", IsActive = true };
            BobUser = new AppUser { Id = Guid.NewGuid(), Email = "bob@example.com", UserName = "bob@example.com", IsActive = true };
            Uow.UserRepository.Items.AddRange([AliceUser, BobUser]);

            AliceWallet = new Wallet { Id = aliceWalletId, UserId = AliceUser.Id, AvailableBalance = aliceBalance, Status = aliceStatus, CurrencyId = 1 };
            BobWallet = new Wallet { Id = bobWalletId, UserId = BobUser.Id, AvailableBalance = bobBalance, Status = bobStatus, CurrencyId = bobCurrencyId };
            Uow.WalletRepository.Items.AddRange([AliceWallet, BobWallet]);

            Service = new TransferService(Uow, Current, new FixedTimeProvider(Now));
        }

        public Task<IdempotentResult<TransactionResultDto>> TransferAsync(
            decimal amount, string key = "k1", string email = "bob@example.com", string? description = null)
            => Service.TransferAsync(new TransferRequestDto { RecipientEmail = email, Amount = amount, Description = description }, key);

        public void AssertNothingRecorded()
        {
            Assert.Empty(Uow.TransactionRepository.Items);
            Assert.Empty(Uow.LedgerRepository.Items);
        }
    }

    // ---------------------------------------------------------------- success

    [Fact]
    public async Task Transfer_moves_the_money_and_records_one_transaction_and_two_ledger_entries()
    {
        var setup = new Setup(aliceBalance: 100m, bobBalance: 50m);

        var outcome = await setup.TransferAsync(40m, "key-1", "bob@example.com", "  Dinner  ");

        Assert.False(outcome.Replayed);
        Assert.Equal(60m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(90m, setup.BobWallet.AvailableBalance);

        var transaction = Assert.Single(setup.Uow.TransactionRepository.Items);
        Assert.Equal(TransactionType.Transfer, transaction.Type);
        Assert.Equal(TransacStatus.Completed, transaction.Status);
        Assert.Equal(40m, transaction.Amount);
        Assert.Equal("Dinner", transaction.Description);
        Assert.Equal("key-1", transaction.IdempotencyKey);
        Assert.Equal(setup.AliceUser.Id, transaction.InitiatedByUserId);
        Assert.Equal(7, transaction.SourceWalletId);
        Assert.Equal(8, transaction.DestinationWalletId);
        Assert.Equal(Now, transaction.CreatedAt);

        Assert.Equal(2, setup.Uow.LedgerRepository.Items.Count);
        var debit = Assert.Single(setup.Uow.LedgerRepository.Items, e => e.Direction == LedgerEntryDirection.Debit);
        Assert.Equal(7, debit.WalletId);
        Assert.Equal(40m, debit.Amount);
        Assert.Equal(60m, debit.BalanceAfter);
        var credit = Assert.Single(setup.Uow.LedgerRepository.Items, e => e.Direction == LedgerEntryDirection.Credit);
        Assert.Equal(8, credit.WalletId);
        Assert.Equal(40m, credit.Amount);
        Assert.Equal(90m, credit.BalanceAfter);
        Assert.Same(transaction, debit.Transaction);
        Assert.Same(transaction, credit.Transaction);

        Assert.Equal("Transfer", outcome.Value.Type);
        Assert.Equal(60m, outcome.Value.BalanceAfter); // the sender's balance
        Assert.Equal("EGP", outcome.Value.CurrencyCode);
    }

    [Fact]
    public async Task Recipient_email_is_matched_ignoring_case_and_spaces()
    {
        var setup = new Setup();

        await setup.TransferAsync(10m, email: "  BOB@Example.com ");

        Assert.Equal(60m, setup.BobWallet.AvailableBalance);
    }

    [Fact]
    public async Task Transferring_the_entire_balance_is_allowed()
    {
        var setup = new Setup(aliceBalance: 100m);

        await setup.TransferAsync(100m);

        Assert.Equal(0m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(150m, setup.BobWallet.AvailableBalance);
    }

    [Fact]
    public async Task Total_money_is_conserved()
    {
        var setup = new Setup(aliceBalance: 100m, bobBalance: 50m);

        await setup.TransferAsync(33.33m);

        Assert.Equal(150m, setup.AliceWallet.AvailableBalance + setup.BobWallet.AvailableBalance);
    }

    // ---------------------------------------------------------------- rejections (nothing recorded)

    [Fact]
    public async Task Insufficient_balance_is_rejected_and_nothing_changes()
    {
        var setup = new Setup(aliceBalance: 100m, bobBalance: 50m);

        await Assert.ThrowsAsync<InsufficientBalanceException>(() => setup.TransferAsync(100.01m));

        Assert.Equal(100m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(50m, setup.BobWallet.AvailableBalance);
        setup.AssertNothingRecorded();
    }

    [Theory]
    [InlineData("alice@example.com")]
    [InlineData("ALICE@EXAMPLE.COM")]
    public async Task Transfer_to_yourself_is_rejected(string email)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<SelfTransferException>(() => setup.TransferAsync(10m, email: email));

        Assert.Equal(100m, setup.AliceWallet.AvailableBalance);
        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Transfer_between_different_currencies_is_rejected()
    {
        var setup = new Setup(bobCurrencyId: 2);

        await Assert.ThrowsAsync<CurrencyMismatchException>(() => setup.TransferAsync(10m));

        Assert.Equal(100m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(50m, setup.BobWallet.AvailableBalance);
        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Unknown_recipient_is_rejected()
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<RecipientNotFoundException>(() => setup.TransferAsync(10m, email: "nobody@example.com"));

        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Deactivated_recipient_is_rejected()
    {
        var setup = new Setup();
        setup.BobUser.IsActive = false;

        await Assert.ThrowsAsync<RecipientNotFoundException>(() => setup.TransferAsync(10m));

        Assert.Equal(100m, setup.AliceWallet.AvailableBalance);
        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Recipient_without_a_wallet_is_rejected()
    {
        var setup = new Setup();
        setup.Uow.WalletRepository.Items.Remove(setup.BobWallet);

        await Assert.ThrowsAsync<RecipientNotFoundException>(() => setup.TransferAsync(10m));

        setup.AssertNothingRecorded();
    }

    [Theory]
    [InlineData(WalletStatus.Frozen)]
    [InlineData(WalletStatus.Suspended)]
    [InlineData(WalletStatus.Closed)]
    public async Task Recipient_wallet_that_cannot_receive_looks_like_a_missing_recipient(WalletStatus status)
    {
        var setup = new Setup(bobStatus: status);

        await Assert.ThrowsAsync<RecipientNotFoundException>(() => setup.TransferAsync(10m));

        Assert.Equal(100m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(50m, setup.BobWallet.AvailableBalance);
        setup.AssertNothingRecorded();
    }

    [Theory]
    [InlineData(WalletStatus.Frozen)]
    [InlineData(WalletStatus.Suspended)]
    [InlineData(WalletStatus.Closed)]
    public async Task Sender_wallet_that_is_not_active_is_rejected(WalletStatus status)
    {
        var setup = new Setup(aliceStatus: status);

        await Assert.ThrowsAsync<WalletNotActiveException>(() => setup.TransferAsync(10m));

        Assert.Equal(100m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(50m, setup.BobWallet.AvailableBalance);
        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Sender_without_a_wallet_throws_not_found()
    {
        var setup = new Setup();
        setup.Uow.WalletRepository.Items.Remove(setup.AliceWallet);

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.TransferAsync(10m));
    }

    // ---------------------------------------------------------------- validation

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    public async Task Invalid_amounts_are_rejected(string raw)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidAmountException>(
            () => setup.TransferAsync(decimal.Parse(raw, CultureInfo.InvariantCulture)));

        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Amount_above_the_maximum_is_rejected()
    {
        var setup = new Setup(aliceBalance: MoneyRules.MaxAmountPerOperation * 2);

        await Assert.ThrowsAsync<InvalidAmountException>(
            () => setup.TransferAsync(MoneyRules.MaxAmountPerOperation + 0.01m));

        setup.AssertNothingRecorded();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("Bob <bob@example.com>")]
    public async Task Missing_or_malformed_recipient_email_is_rejected(string? email)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(() => setup.TransferAsync(10m, email: email!));

        setup.AssertNothingRecorded();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("a/b")]
    public async Task Missing_or_malformed_idempotency_key_is_rejected(string? key)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(() => setup.TransferAsync(10m, key!));

        setup.AssertNothingRecorded();
    }

    [Fact]
    public async Task Description_longer_than_250_characters_is_rejected()
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(() => setup.TransferAsync(10m, description: new string('x', 251)));
    }

    // ---------------------------------------------------------------- idempotency

    [Fact]
    public async Task Repeating_the_same_transfer_replays_it_without_moving_money_again()
    {
        var setup = new Setup(aliceBalance: 100m, bobBalance: 50m);

        var first = await setup.TransferAsync(30m, "same-key");
        var second = await setup.TransferAsync(30.00m, "same-key");

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal(first.Value.ReferenceNumber, second.Value.ReferenceNumber);
        Assert.Equal(70m, second.Value.BalanceAfter);
        Assert.Equal(70m, setup.AliceWallet.AvailableBalance);
        Assert.Equal(80m, setup.BobWallet.AvailableBalance);
        Assert.Single(setup.Uow.TransactionRepository.Items);
        Assert.Equal(2, setup.Uow.LedgerRepository.Items.Count);
    }

    [Fact]
    public async Task Replay_still_works_after_the_recipient_was_deactivated()
    {
        var setup = new Setup();
        await setup.TransferAsync(30m, "same-key");
        setup.BobUser.IsActive = false;

        var replay = await setup.TransferAsync(30m, "same-key");

        Assert.True(replay.Replayed);
        Assert.Single(setup.Uow.TransactionRepository.Items);
    }

    [Fact]
    public async Task Same_key_with_a_different_amount_is_a_conflict()
    {
        var setup = new Setup();
        await setup.TransferAsync(10m, "same-key");

        await Assert.ThrowsAsync<IdempotencyConflictException>(() => setup.TransferAsync(20m, "same-key"));

        Assert.Equal(90m, setup.AliceWallet.AvailableBalance);
    }

    [Fact]
    public async Task Same_key_with_a_different_recipient_is_a_conflict()
    {
        var setup = new Setup();
        await setup.TransferAsync(10m, "same-key");

        await Assert.ThrowsAsync<IdempotencyConflictException>(
            () => setup.TransferAsync(10m, "same-key", email: "carol@example.com"));

        Assert.Single(setup.Uow.TransactionRepository.Items);
    }

    [Fact]
    public async Task A_rejected_transfer_does_not_consume_the_idempotency_key()
    {
        var setup = new Setup(aliceBalance: 100m);
        await Assert.ThrowsAsync<InsufficientBalanceException>(() => setup.TransferAsync(150m, "k"));

        setup.AliceWallet.AvailableBalance = 200m;
        var retry = await setup.TransferAsync(150m, "k");

        Assert.False(retry.Replayed);
        Assert.Equal(50m, setup.AliceWallet.AvailableBalance);
        Assert.Single(setup.Uow.TransactionRepository.Items);
    }

    // ---------------------------------------------------------------- deadlock avoidance

    [Fact]
    public async Task Wallets_are_locked_lowest_wallet_id_first_when_the_sender_has_the_higher_id()
    {
        var setup = new Setup(aliceWalletId: 9, bobWalletId: 3);

        await setup.TransferAsync(10m);

        Assert.Equal(new[] { setup.BobUser.Id, setup.AliceUser.Id }, setup.Uow.WalletRepository.LockedUserIds);
    }

    [Fact]
    public async Task Wallets_are_locked_lowest_wallet_id_first_when_the_sender_has_the_lower_id()
    {
        var setup = new Setup(aliceWalletId: 3, bobWalletId: 9);

        await setup.TransferAsync(10m);

        Assert.Equal(new[] { setup.AliceUser.Id, setup.BobUser.Id }, setup.Uow.WalletRepository.LockedUserIds);
    }
}