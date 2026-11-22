using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartWallet.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreateDefaultWalletsAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Refuse to choose between existing wallets: review duplicate owners before applying.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Wallet] GROUP BY [UserId] HAVING COUNT(*) > 1)
                    THROW 50001, 'Cannot enforce one wallet per user: duplicate wallets exist.', 1;

                IF NOT EXISTS (SELECT 1 FROM [Currency] WHERE [Code] = 'EGP')
                    INSERT INTO [Currency] ([Code], [Name]) VALUES ('EGP', 'Egyptian Pound');

                IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [NormalizedName] = 'USER')
                    INSERT INTO [AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
                    VALUES (NEWID(), 'User', 'USER', CONVERT(nvarchar(36), NEWID()));

                IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [NormalizedName] = 'ADMIN')
                    INSERT INTO [AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
                    VALUES (NEWID(), 'Admin', 'ADMIN', CONVERT(nvarchar(36), NEWID()));

                INSERT INTO [Wallet] ([AvailableBalance], [PendingBalance], [Status], [CreatedAt], [UpdatedAt], [UserId], [CurrencyId])
                SELECT 0, 0, 0, SYSUTCDATETIME(), SYSUTCDATETIME(), u.[Id], c.[Id]
                FROM [AspNetUsers] u
                CROSS JOIN [Currency] c
                WHERE c.[Code] = 'EGP'
                  AND NOT EXISTS (SELECT 1 FROM [Wallet] w WHERE w.[UserId] = u.[Id]);

                INSERT INTO [AspNetUserRoles] ([UserId], [RoleId])
                SELECT u.[Id], r.[Id]
                FROM [AspNetUsers] u
                CROSS JOIN [AspNetRoles] r
                WHERE r.[NormalizedName] = 'USER'
                  AND NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] ur WHERE ur.[UserId] = u.[Id]);
                """);
            migrationBuilder.DropIndex(
                name: "IX_Wallet_UserId",
                table: "Wallet");

            migrationBuilder.CreateIndex(
                name: "IX_Wallet_UserId",
                table: "Wallet",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Wallet_UserId",
                table: "Wallet");

            migrationBuilder.CreateIndex(
                name: "IX_Wallet_UserId",
                table: "Wallet",
                column: "UserId");
        }
    }
}

