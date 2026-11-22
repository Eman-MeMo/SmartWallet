using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Net.NetworkInformation;
using System.Text;

namespace SmartWallet.Domain.Entities
{
    public class Ledger
    {
        public int Id { get; set; }
        public LedgerAccountType AccountType { get; set; }
        public string Status { get; set; }
        public DateTime CreatedAt { get; set; }
        [ForeignKey("Wallet")]
        public int WalletId { get; set; }
        public Wallet Wallet { get; set; }
        [ForeignKey("Currency")]
        public int CurrencyId { get; set; }
        public Currency Currency { get; set; }
    }
}
