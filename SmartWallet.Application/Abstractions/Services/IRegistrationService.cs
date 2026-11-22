using SmartWallet.Application.DTOs.Auth;
namespace SmartWallet.Application.Abstractions.Services;
public interface IRegistrationService
{
    Task<RegistrationResultDto> RegisterAsync(RegisterRequestDto request, CancellationToken cancellationToken = default);
}


