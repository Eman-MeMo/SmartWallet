using SmartWallet.Application.DTOs.Auth;
namespace SmartWallet.Application.Abstractions.Services;
public interface ILoginService
{
    Task<LoginResultDto?> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default);
}

