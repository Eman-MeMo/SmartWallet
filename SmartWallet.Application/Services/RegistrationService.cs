using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Application.Exceptions;

namespace SmartWallet.Application.Services;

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

        var currencies = await _unitOfWork.Currencies.FindAsync(currency => currency.Code == "EGP", cancellationToken);
        var currency = currencies.SingleOrDefault()
            ?? throw new InvalidOperationException("Default currency EGP is not configured.");

        await _unitOfWork.Wallets.AddAsync(new Wallet
        {
            UserId = user.Id,
            CurrencyId = currency.Id,
            AvailableBalance = 0,
            PendingBalance = 0,
            Status = WalletStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        }, cancellationToken);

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





