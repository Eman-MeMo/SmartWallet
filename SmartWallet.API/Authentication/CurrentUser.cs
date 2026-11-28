using SmartWallet.Application.Abstractions;
using System.Security.Claims;
namespace SmartWallet.API.Authentication
{
    public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
    {
        public Guid UserId
        {
            get
            {
                var principal = accessor.HttpContext?.User;
                var value = principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal?.FindFirstValue("sub");
                return Guid.TryParse(value, out var id)
                    ? id
                    : throw new UnauthorizedAccessException("No authenticated user.");
            }
        }
    }
}
