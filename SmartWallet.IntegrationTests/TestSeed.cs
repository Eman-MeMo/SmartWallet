using Microsoft.AspNetCore.Identity;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

public static class TestSeed
{
    public static async Task AddDefaultsAsync(SmartWalletContext context)
    {
        context.Currency.Add(new Currency { Code = "EGP", Name = "Egyptian Pound" });
        context.Roles.AddRange(
            new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = "User", NormalizedName = "USER", ConcurrencyStamp = Guid.NewGuid().ToString() },
            new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = "Admin", NormalizedName = "ADMIN", ConcurrencyStamp = Guid.NewGuid().ToString() });
        await context.SaveChangesAsync();
    }
}
