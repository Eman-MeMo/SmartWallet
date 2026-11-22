using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Domain.Enums
{
    public enum TransacStatus
    {
        Pending,
        Processing,
        Completed,
        Failed,
        Cancelled,
        Reversed,
    }
}
