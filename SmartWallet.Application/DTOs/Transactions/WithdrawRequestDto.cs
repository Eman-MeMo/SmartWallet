using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.Transactions
{
    public class WithdrawRequestDto
    {
        public decimal Amount { get; set; }
        public string? Description { get; set; }
    }
}
