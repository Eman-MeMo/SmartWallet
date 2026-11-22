namespace SmartWallet.Application.DTOs.Auth;

public class RegistrationResultDto
{
    public Guid? UserId { get; set; }
    public IReadOnlyList<string> Errors { get; set; } = Array.Empty<string>();

    public bool Succeeded => UserId.HasValue;
}
