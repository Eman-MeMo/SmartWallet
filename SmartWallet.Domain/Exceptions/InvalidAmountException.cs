using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Domain.Exceptions
{
    public class InvalidAmountException(string message) : DomainException(message);
}
