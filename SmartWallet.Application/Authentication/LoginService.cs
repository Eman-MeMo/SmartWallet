using SmartWallet.Application.Abstractions;
using SmartWallet.Application.DTOs.Auth;
namespace SmartWallet.Application.Authentication;
public class LoginService(IUnitOfWork unitOfWork) : ILoginService
{
    public async Task<Guid?> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return null;

        var user = await unitOfWork.Users.GetByEmailAsync(request.Email.Trim(), cancellationToken);
        if (user == null || !user.IsActive)
            return null;

        return await unitOfWork.Users.CheckPasswordAsync(user, request.Password, cancellationToken) ? user.Id : null;
    }
}
