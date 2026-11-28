using SmartWallet.Domain.Exceptions;

namespace SmartWallet.Domain;

public static class MoneyRules
{
    public const int MaxDecimalPlaces = 2;
    public const decimal MaxAmountPerOperation = 1_000_000m;

    public static void EnsureValidAmount(decimal amount)
    {
        if (amount <= 0)
            throw new InvalidAmountException("Amount must be greater than zero.");

        if (decimal.Round(amount, MaxDecimalPlaces) != amount)
            throw new InvalidAmountException($"Amount cannot have more than {MaxDecimalPlaces} decimal places.");
    }
}