namespace SmartWallet.Application.Abstractions.Services;

public interface IVerificationEmailTemplate
{
    string CreateHtml(string firstName, string code);
}
