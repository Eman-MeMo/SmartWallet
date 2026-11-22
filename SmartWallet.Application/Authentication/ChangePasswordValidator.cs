using SmartWallet.Application.DTOs.Auth;

namespace SmartWallet.Application.Authentication;

public static class ChangePasswordValidator
{
    public static bool IsValid(ChangePasswordRequestDto request)
    {
        return !string.IsNullOrEmpty(request.CurrentPassword)
            && !string.IsNullOrEmpty(request.NewPassword)
            && request.NewPassword == request.ConfirmPassword;
    }
}
