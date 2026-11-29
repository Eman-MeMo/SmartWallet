using SmartWallet.Domain.Exceptions;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Exceptions
{
        public class SelfTransferException() : DomainException("You cannot transfer money to yourself.");

        public class CurrencyMismatchException()
            : DomainException("Transfers are only allowed between wallets with the same currency.");
}
