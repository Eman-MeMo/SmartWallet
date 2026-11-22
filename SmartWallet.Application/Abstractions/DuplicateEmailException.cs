namespace SmartWallet.Application.Abstractions;
public class DuplicateEmailException(Exception innerException) : Exception("Email is already registered.", innerException);
