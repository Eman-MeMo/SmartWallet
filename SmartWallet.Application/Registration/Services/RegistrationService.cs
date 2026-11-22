using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Domain.Entities;

namespace SmartWallet.Application.Registration.Services;

public sealed class RegistrationService : IRegistrationService
{
    private readonly IUnitOfWork _unitOfWork;

    public RegistrationService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<RegistrationResultDto> RegisterAsync(
        RegisterRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var errors = RegistrationValidator.Validate(request);
        if (errors.Count > 0)
        {
            return new RegistrationResultDto { Errors = errors };
        }

        var email = request.Email.Trim();
        var now = DateTime.UtcNow;

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = request.PhoneNumber.Trim(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var identityErrors = await _unitOfWork.Users.AddAsync(user, request.Password, cancellationToken);
        if (identityErrors.Count > 0)
        {
            return new RegistrationResultDto { Errors = identityErrors };
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateEmailException)
        {
            return new RegistrationResultDto { Errors = ["Email is already registered."] };
        }

        return new RegistrationResultDto { UserId = user.Id };
    }
}




