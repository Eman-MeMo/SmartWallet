using SmartWallet.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Domain.Exceptions
{
    public class WalletNotActiveException(WalletStatus status)
    : DomainException($"Wallet is {status.ToString().ToLowerInvariant()} and cannot be used for this operation.");
}
