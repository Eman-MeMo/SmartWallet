using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;

namespace SmartWallet.IntegrationTests;

/// <summary>
/// Test-only context for tests that create triggers to inject failures. SQL Server rejects INSERT/UPDATE ... OUTPUT
/// on a table that has a trigger (error 334), so for the tables written by money operations EF must read generated
/// values (ids, RowVersion) with a separate SELECT instead. Production keeps the normal mapping.
/// </summary>
public sealed class TriggerFriendlyContext(DbContextOptions<SmartWalletContext> options) : SmartWalletContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Wallet>().ToTable(t => t.UseSqlOutputClause(false));
        modelBuilder.Entity<Transaction>().ToTable(t => t.UseSqlOutputClause(false));
        modelBuilder.Entity<LedgerEntry>().ToTable(t => t.UseSqlOutputClause(false));
    }
}