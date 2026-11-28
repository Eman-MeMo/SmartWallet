using SmartWallet.Domain.Enums;
using SmartWallet.Domain.Exceptions;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Net.NetworkInformation;
using System.Text;

namespace SmartWallet.Domain.Entities
{
    public class Wallet
    {
        public int Id { get; set; }
        public decimal AvailableBalance { get; set; }
        public decimal PendingBalance { get; set; }
        public WalletStatus Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public byte[] RowVersion { get; private set; } = null!;

        [ForeignKey("User")]
        public Guid UserId { get; set; }
        public AppUser User { get; set; } = null!;

        [ForeignKey("Currency")]
        public int CurrencyId { get; set; }
        public Currency Currency { get; set; } = null!;

        public void EnsureActive()
        {
            if (Status != WalletStatus.Active)
                throw new WalletNotActiveException(Status);
        }

        public void Credit(decimal amount, DateTime nowUtc)
        {
            MoneyRules.EnsureValidAmount(amount);
            EnsureActive();

            AvailableBalance += amount;
            UpdatedAt = nowUtc;
        }

        public void Debit(decimal amount, DateTime nowUtc)
        {
            MoneyRules.EnsureValidAmount(amount);
            EnsureActive();

            if (amount > AvailableBalance)
                throw new InsufficientBalanceException();

            AvailableBalance -= amount;
            UpdatedAt = nowUtc;
        }
    }
}