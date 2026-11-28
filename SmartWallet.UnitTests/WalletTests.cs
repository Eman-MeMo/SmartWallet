using System.Globalization;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Domain.Exceptions;

namespace SmartWallet.UnitTests;

public class WalletTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private static Wallet NewWallet(decimal balance = 100m, WalletStatus status = WalletStatus.Active)
        => new() { Id = 1, AvailableBalance = balance, Status = status };

    private static decimal D(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    [Fact]
    public void Credit_increases_balance_and_bumps_version()
    {
        var wallet = NewWallet(100m);
        wallet.Credit(25.50m, Now);

        Assert.Equal(125.50m, wallet.AvailableBalance);
        Assert.Equal(Now, wallet.UpdatedAt);
    }

    [Fact]
    public void Debit_decreases_balance_and_bumps_version()
    {
        var wallet = NewWallet(100m);
        wallet.Debit(40m, Now);

        Assert.Equal(60m, wallet.AvailableBalance);
    }

    [Fact]
    public void Debit_of_the_entire_balance_is_allowed()
    {
        var wallet = NewWallet(100m);
        wallet.Debit(100m, Now);
        Assert.Equal(0m, wallet.AvailableBalance);
    }

    [Fact]
    public void Debit_more_than_balance_throws_and_leaves_wallet_unchanged()
    {
        var wallet = NewWallet(100m);

        Assert.Throws<InsufficientBalanceException>(() => wallet.Debit(100.01m, Now));

        Assert.Equal(100m, wallet.AvailableBalance);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0.01")]
    [InlineData("1.001")]
    [InlineData("10.123")]
    public void Invalid_amounts_are_rejected_by_credit_and_debit(string raw)
    {
        var wallet = NewWallet(100m);
        var amount = D(raw);

        Assert.Throws<InvalidAmountException>(() => wallet.Credit(amount, Now));
        Assert.Throws<InvalidAmountException>(() => wallet.Debit(amount, Now));

        Assert.Equal(100m, wallet.AvailableBalance);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("1")]
    [InlineData("1.5")]
    [InlineData("10.500")] // trailing zeros are not extra precision
    public void Valid_amounts_are_accepted(string raw)
    {
        var wallet = NewWallet(100m);
        wallet.Credit(D(raw), Now);
        Assert.Equal(100m + D(raw), wallet.AvailableBalance);
    }

    [Theory]
    [InlineData(WalletStatus.Frozen)]
    [InlineData(WalletStatus.Suspended)]
    [InlineData(WalletStatus.Closed)]
    public void Non_active_wallets_reject_credit_and_debit(WalletStatus status)
    {
        var wallet = NewWallet(100m, status);

        Assert.Throws<WalletNotActiveException>(() => wallet.Credit(10m, Now));
        Assert.Throws<WalletNotActiveException>(() => wallet.Debit(10m, Now));

        Assert.Equal(100m, wallet.AvailableBalance);
    }

    [Fact]
    public void Credit_and_debit_do_not_touch_pending_balance()
    {
        var wallet = NewWallet(100m);
        wallet.PendingBalance = 7m;
        wallet.Credit(10m, Now);
        wallet.Debit(5m, Now);
        Assert.Equal(7m, wallet.PendingBalance);
    }
}
