using SmartWallet.Application.Exceptions;
using SmartWallet.Domain;
using SmartWallet.Domain.Exceptions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SmartWallet.Application.Services
{
    public static class MoneyRequestValidator
    {
        private const int MaxDescriptionLength = 250;
        private static readonly Regex KeyPattern = new("^[A-Za-z0-9_.:-]{1,100}$", RegexOptions.Compiled);

        public static string ValidateIdempotencyKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidRequestException("Idempotency-Key header is required.");

            key = key.Trim();
            if (!KeyPattern.IsMatch(key))
                throw new InvalidRequestException("Idempotency-Key must be 1-100 characters: letters, digits, '-', '_', '.' or ':'.");

            return key;
        }

        public static void ValidateAmount(decimal amount)
        {
            MoneyRules.EnsureValidAmount(amount);

            if (amount > MoneyRules.MaxAmountPerOperation)
                throw new InvalidAmountException($"Amount cannot exceed {MoneyRules.MaxAmountPerOperation.ToString("0.##", CultureInfo.InvariantCulture)} per operation.");
        }

        public static string? NormalizeDescription(string? description)
        {
            var trimmed = description?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return null;

            if (trimmed.Length > MaxDescriptionLength)
                throw new InvalidRequestException($"Description cannot exceed {MaxDescriptionLength} characters.");

            return trimmed;
        }
        public static string Hash(string operation, decimal amount, string? description)
        {
            var payload = string.Create(CultureInfo.InvariantCulture, $"{operation}|{amount:0.00}|{description}");
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        }
    }
}
