using SmartWallet.Application.DTOs.Auth;
namespace SmartWallet.Application.Authentication;
public interface ILoginService
{
    Task<LoginResultDto?> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default);
}
