using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Domain.Exceptions
{
    public abstract class DomainException(string message) : Exception(message);
}
