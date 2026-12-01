using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.TransactionHistory
{
    public record TransactionFilter(
        TransactionType? Type,
        TransacStatus? Status,
        DateTime? FromUtc,   
        DateTime? ToUtc);  
}
