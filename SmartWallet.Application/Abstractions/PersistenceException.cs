namespace SmartWallet.Application.Abstractions;
public sealed class PersistenceException(Exception innerException) : Exception("Database changes could not be saved.", innerException);
