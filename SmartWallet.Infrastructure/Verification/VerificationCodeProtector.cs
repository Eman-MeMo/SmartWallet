using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using SmartWallet.Application.Abstractions.Services;

namespace SmartWallet.Infrastructure.Verification;

public class VerificationCodeProtector : IVerificationCodeProtector
{
    private readonly IDataProtector _protector;

    public VerificationCodeProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("SmartWallet.EmailVerification.v1");
    }

    public string Protect(string code) => _protector.Protect(code);

    public bool Matches(string protectedCode, string code)
    {
        try
        {
            var stored = _protector.Unprotect(protectedCode);
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(stored));
        }
        catch (CryptographicException) { return false; }
    }
}
