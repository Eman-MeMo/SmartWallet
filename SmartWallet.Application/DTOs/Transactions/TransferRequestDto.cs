using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.Transactions
{
    public class TransferRequestDto
    {
        public string? RecipientEmail { get; set; }
        public decimal Amount { get; set; }
        public string? Description { get; set; }
    }
}
