namespace SmartWallet.Application.DTOs.Auth;

public class LoginResultDto
{
    public Guid UserId { get; set; }
    public string SecurityStampHash { get; set; } = string.Empty;
}
