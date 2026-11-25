namespace SmartWallet.Application.Abstractions.Services;

public interface IVerificationCodeProtector
{
    string Protect(string code);
    bool Matches(string protectedCode, string code);
}
