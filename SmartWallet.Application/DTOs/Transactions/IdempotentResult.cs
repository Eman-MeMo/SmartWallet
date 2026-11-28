using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.DTOs.Transactions
{
    public record IdempotentResult<T>(T Value, bool Replayed);
}
