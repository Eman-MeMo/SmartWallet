using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Application.Registration.Services;

namespace SmartWallet.UnitTests;

public class PhoneNumberValidationTests
{
    [Theory]
    [InlineData("01234567890", true)]
    [InlineData(" 01234567890 ", true)]
    [InlineData("0123456789", false)]
    [InlineData("012345678901", false)]
    [InlineData("01234a67890", false)]
    [InlineData("012-4567890", false)]
    [InlineData("٠١٢٣٤٥٦٧٨٩٠", false)]
    [InlineData("", false)]
    public void Phone_number_requires_exactly_eleven_ascii_digits(string phone, bool expectedValid)
    {
        var request = new RegisterRequestDto
        {
            FirstName = "Jane",
            LastName = "Doe",
            Email = "jane@example.com",
            PhoneNumber = phone,
            Password = "Password1!",
            ConfirmPassword = "Password1!"
        };

        var errors = RegistrationValidator.Validate(request);

        Assert.Equal(expectedValid, !errors.Contains("Phone number must contain exactly 11 digits."));
    }
}
