using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using System.Transactions;

namespace SmartWallet.Domain.Entities
{
    public class Transaction
    {
        public int Id { get; set; }
        public string ReferenceNumber { get; set; }
        public TransactionType Type { get; set; }
        public TransacStatus Status { get; set; }
        public decimal Amount { get; set; }
        public string Description { get; set; }
        public string IdempotencyKey { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ProcessedAt { get; set; }

        [ForeignKey("Currency")]
        public int CurrencyId { get; set; }
        public Currency Currency { get; set; }

        [ForeignKey("SourceWallet")]
        public int? SourceWalletId { get; set; }
        public Wallet? SourceWallet { get; set; }

        [ForeignKey("DestinationWallet")]
        public int? DestinationWalletId { get; set; }
        public Wallet? DestinationWallet { get; set; }

    }
}
