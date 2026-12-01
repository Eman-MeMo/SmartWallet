using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Exceptions
{
    public class WalletNotFoundException() : Exception("Wallet was not found.");
    public class IdempotencyConflictException() : Exception("Idempotency-Key was already used with a different request.");
    public class DuplicateIdempotencyKeyException(Exception innerException)
        : Exception("A request with this Idempotency-Key already exists.", innerException);
    public class ConcurrencyConflictException(Exception innerException)
        : Exception("The operation conflicted with another request. Please retry.", innerException);
    public class InvalidRequestException(string message) : Exception(message);
    public sealed class RecipientNotFoundException() : Exception("Recipient was not found or cannot receive transfers.");
    public sealed class TransactionNotFoundException() : Exception("Transaction was not found.");
}
