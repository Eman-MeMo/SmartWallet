using System.Globalization;
using System.Net.Mail;
using SmartWallet.Application.DTOs.Auth;
namespace SmartWallet.Application.Registration.Services;
public static class RegistrationValidator
{
    public static List<string> Validate(RegisterRequestDto request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.FirstName) || request.FirstName.Trim().Length > 100) errors.Add("First name is required and must be at most 100 characters.");
        if (string.IsNullOrWhiteSpace(request.LastName) || request.LastName.Trim().Length > 100) errors.Add("Last name is required and must be at most 100 characters.");
        if (!IsValidEmail(request.Email)) errors.Add("A valid email is required.");
        if (string.IsNullOrWhiteSpace(request.PhoneNumber) || request.PhoneNumber.Trim().Length != 11 || !request.PhoneNumber.Trim().All(c => c >= '0' && c <= '9')) errors.Add("Phone number must contain exactly 11 digits.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("Password is required.");
        if (request.Password != request.ConfirmPassword) errors.Add("Passwords do not match.");
        return errors;
    }
    private static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        email = email.Trim();
        if (email.Length > 254 || !MailAddress.TryCreate(email, out var address) ||
            !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
            return false;

        var separator = email.LastIndexOf('@');
        if (separator <= 0 || separator > 64 || email[..separator].Contains(".."))
            return false;

        string domain;
        try
        {
            domain = new IdnMapping().GetAscii(email[(separator + 1)..]);
        }
        catch (ArgumentException)
        {
            return false;
        }

        var labels = domain.Split('.');
        if (labels.Length < 2 || domain.Length > 253)
            return false;

        foreach (var label in labels)
        {
            if (label.Length == 0 || label.Length > 63 ||
                label[0] == '-' || label[^1] == '-' ||
                !label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
                return false;
        }

        var topLevelDomain = labels[^1];
        return topLevelDomain.Length >= 2 &&
               (topLevelDomain.StartsWith("xn--", StringComparison.OrdinalIgnoreCase) ||
                topLevelDomain.All(char.IsAsciiLetter));
    }
}




