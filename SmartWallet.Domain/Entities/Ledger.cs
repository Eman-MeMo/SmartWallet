using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Net.NetworkInformation;
using System.Text;

namespace SmartWallet.Domain.Entities
{
    public class LedgerEntry
    {
        public int Id { get; set; }
        public LedgerEntryDirection Direction { get; set; }
        public decimal Amount { get; set; }
        public decimal BalanceAfter { get; set; }
        public DateTime CreatedAt { get; set; }

        public int TransactionId { get; set; }
        public Transaction Transaction { get; set; } = null!;

        public int WalletId { get; set; }
        public Wallet Wallet { get; set; } = null!;
    }

}
