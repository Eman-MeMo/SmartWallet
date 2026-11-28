using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Domain.Exceptions
{
    public class InsufficientBalanceException() : DomainException("Insufficient balance.");
}
