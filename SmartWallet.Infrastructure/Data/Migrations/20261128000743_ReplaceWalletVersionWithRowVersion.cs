using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartWallet.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceWalletVersionWithRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "Wallet");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Wallet",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Wallet");

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Wallet",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }
    }
}
