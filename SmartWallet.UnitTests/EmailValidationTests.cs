using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Application.Registration.Services;

namespace SmartWallet.UnitTests;

public class EmailValidationTests
{
    [Theory]
    [InlineData("test@gmail", false)]
    [InlineData("test@gmail.com", true)]
    [InlineData(" user.name+tag@example.co.uk ", true)]
    [InlineData("user@sub.example.com", true)]
    [InlineData("user@.com", false)]
    [InlineData("user@example..com", false)]
    [InlineData("user@-example.com", false)]
    [InlineData("user@example.c", false)]
    [InlineData("user@example.123", false)]
    [InlineData("user@@example.com", false)]
    [InlineData("user..name@example.com", false)]
    [InlineData("Name <user@example.com>", false)]
    [InlineData("", false)]
    public void Registration_requires_complete_email_address(string email, bool expectedValid)
    {
        var request = new RegisterRequestDto
        {
            FirstName = "Jane", LastName = "Doe",
            Email = email, PhoneNumber = "01234567890",
            Password = "Password1!", ConfirmPassword = "Password1!"
        };

        var errors = RegistrationValidator.Validate(request);

        Assert.Equal(expectedValid, !errors.Contains("A valid email is required."));
    }
}
