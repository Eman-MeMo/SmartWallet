using System.ComponentModel.DataAnnotations;
using SmartWallet.Application.DTOs.Auth;
namespace SmartWallet.Application.Registration.Services;
public static class RegistrationValidator
{
    public static List<string> Validate(RegisterRequestDto request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.FirstName) || request.FirstName.Trim().Length > 100) errors.Add("First name is required and must be at most 100 characters.");
        if (string.IsNullOrWhiteSpace(request.LastName) || request.LastName.Trim().Length > 100) errors.Add("Last name is required and must be at most 100 characters.");
        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Trim().Length > 256 || !new EmailAddressAttribute().IsValid(request.Email.Trim())) errors.Add("A valid email is required.");
        if (string.IsNullOrWhiteSpace(request.PhoneNumber) || request.PhoneNumber.Trim().Length > 32 || !new PhoneAttribute().IsValid(request.PhoneNumber.Trim())) errors.Add("A valid phone number is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("Password is required.");
        if (request.Password != request.ConfirmPassword) errors.Add("Passwords do not match.");
        return errors;
    }
}


