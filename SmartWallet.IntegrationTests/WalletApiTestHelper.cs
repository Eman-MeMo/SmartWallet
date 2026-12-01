using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace SmartWallet.IntegrationTests;

public static class WalletApiTestHelper
{
    public static string Body(decimal amount, string? description = null)
        => JsonSerializer.Serialize(new { amount, description });

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string json, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (key is not null)
            request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    /// <summary>The wallet balance of this user, plus the total number of transactions and ledger entries.</summary>
    public static async Task<(decimal Balance, int Transactions, int LedgerEntries)> SnapshotAsync(TestApp app, string email)
    {
        await using var db = app.Db.CreateContext();
        var wallet = await db.Wallet.AsNoTracking().SingleAsync(w => w.User.Email == email);
        return (wallet.AvailableBalance, await db.Transaction.CountAsync(), await db.LedgerEntry.CountAsync());
    }

    /// <summary>Sets the balance directly in the database (no transaction / ledger entry is created).</summary>
    public static async Task SetBalanceAsync(TestApp app, string email, decimal balance)
    {
        await using var db = app.Db.CreateContext();
        var wallet = await db.Wallet.SingleAsync(w => w.User.Email == email);
        wallet.AvailableBalance = balance;
        await db.SaveChangesAsync();
    }
    public static async Task<string> WalletFingerprintAsync(TestApp app)
    {
        await using var db = app.Db.CreateContext();
        var wallets = await db.Wallet.AsNoTracking().OrderBy(w => w.Id).ToListAsync();
        return string.Join(";", wallets.Select(w =>
            $"{w.Id}:{w.AvailableBalance}:{w.Status}:{Convert.ToHexString(w.RowVersion)}"));
    }
}