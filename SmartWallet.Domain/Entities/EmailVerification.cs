namespace SmartWallet.Domain.Entities;
public class EmailVerification
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string ProtectedCode { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime LastSentAt { get; set; }
    public int FailedAttempts { get; set; }
    public Guid Version { get; set; }
}
