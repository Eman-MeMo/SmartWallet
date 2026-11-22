using SmartWallet.Application.Authentication;
using SmartWallet.Application.DTOs.Auth;

namespace SmartWallet.UnitTests;

public class ChangePasswordValidatorTests
{
    [Theory]
    [InlineData("old", "NewPassword1!", "NewPassword1!", true)]
    [InlineData("", "NewPassword1!", "NewPassword1!", false)]
    [InlineData("old", "", "", false)]
    [InlineData("old", "NewPassword1!", "different", false)]
    public void Validates_required_passwords_and_confirmation(string current, string next, string confirmation, bool expected)
    {
        var request = new ChangePasswordRequestDto { CurrentPassword = current, NewPassword = next, ConfirmPassword = confirmation };
        Assert.Equal(expected, ChangePasswordValidator.IsValid(request));
    }
}
