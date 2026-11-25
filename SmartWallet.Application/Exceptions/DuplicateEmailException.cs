namespace SmartWallet.Application.Exceptions;
public class DuplicateEmailException(Exception innerException) : Exception("Email is already registered.", innerException);

