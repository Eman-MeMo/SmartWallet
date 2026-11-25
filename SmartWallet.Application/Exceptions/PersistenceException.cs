namespace SmartWallet.Application.Exceptions;
public sealed class PersistenceException(Exception innerException) : Exception("Database changes could not be saved.", innerException);
