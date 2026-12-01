using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.TransactionHistory
{
    public class TransactionHistoryQueryDto
    {
        public string? Type { get; set; }
        public string? Status { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
        public int? Page { get; set; }
        public int? PageSize { get; set; }
    }
}
