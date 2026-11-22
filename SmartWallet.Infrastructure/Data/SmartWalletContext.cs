using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Infrastructure.Data
{
    public class SmartWalletContext(DbContextOptions<SmartWalletContext> options) : IdentityDbContext<AppUser, Microsoft.AspNetCore.Identity.IdentityRole<Guid>, Guid>(options)
    {

        override protected void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<AppUser>().HasIndex(u => u.NormalizedEmail).IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
            modelBuilder.Entity<EmailVerification>(entity =>
            {
                entity.HasKey(x => x.UserId);
                entity.Property(x => x.Version).IsConcurrencyToken();
                entity.HasOne(x => x.User).WithOne().HasForeignKey<EmailVerification>(x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<Currency>(entity =>
            {
                entity.Property(e => e.Code)
                    .IsRequired()
                    .HasMaxLength(3);
                entity.HasIndex(e => e.Code)
                    .IsUnique();
            });
            modelBuilder.Entity<Ledger>()
                .HasOne(ledger => ledger.Currency)
                .WithMany()
                .HasForeignKey(ledger => ledger.CurrencyId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Wallet>(entity =>
            {
                entity.HasIndex(w => w.UserId).IsUnique();
                entity.Property(w => w.AvailableBalance).HasPrecision(20, 4);
                entity.Property(w => w.PendingBalance).HasPrecision(20, 4);
            });
            modelBuilder.Entity<Transaction>(entity =>
            {
                entity.Property(t => t.Amount).HasPrecision(20, 4);
                entity.Property(t => t.IdempotencyKey)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.HasIndex(t => t.IdempotencyKey)
                    .IsUnique();

                entity.HasOne(x => x.SourceWallet)
                    .WithMany()
                    .HasForeignKey(x => x.SourceWalletId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.DestinationWallet)
                    .WithMany()
                    .HasForeignKey(x => x.DestinationWalletId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
        public DbSet<Currency> Currency { get; set; }
        public DbSet<Wallet> Wallet { get; set; }
        public DbSet<Ledger> Ledger { get; set; }
        public DbSet<AppUser> AppUser { get; set; }
        public DbSet<Transaction> Transaction { get; set; }

    }

}




