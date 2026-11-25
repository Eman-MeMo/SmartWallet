using System.Security.Cryptography;
using System.Text;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Auth;

namespace SmartWallet.Application.Services;
public class LoginService(IUnitOfWork unitOfWork) : ILoginService
{
    public async Task<LoginResultDto?> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return null;

        var user = await unitOfWork.Users.GetByEmailAsync(request.Email.Trim(), cancellationToken);
        if (user == null || !user.IsActive || !user.EmailConfirmed || string.IsNullOrEmpty(user.SecurityStamp))
            return null;

        // Capture the stamp associated with the password hash that was loaded.
        var stamp = user.SecurityStamp;
        if (!await unitOfWork.Users.CheckPasswordAsync(user, request.Password, cancellationToken))
            return null;

        return new LoginResultDto
        {
            UserId = user.Id,
            SecurityStampHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)))
        };
    }
}
