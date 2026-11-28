using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartWallet.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletMoneySupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ledger");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_DestinationWalletId",
                table: "Transaction");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_IdempotencyKey",
                table: "Transaction");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_SourceWalletId",
                table: "Transaction");

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Wallet",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AlterColumn<string>(
                name: "ReferenceNumber",
                table: "Transaction",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Transaction",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<Guid>(
                name: "InitiatedByUserId",
                table: "Transaction",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "RequestHash",
                table: "Transaction",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "LedgerEntry",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(20,4)", precision: 20, scale: 4, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(20,4)", precision: 20, scale: 4, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TransactionId = table.Column<int>(type: "int", nullable: false),
                    WalletId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerEntry", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LedgerEntry_Transaction_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "Transaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LedgerEntry_Wallet_WalletId",
                        column: x => x.WalletId,
                        principalTable: "Wallet",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_DestinationWalletId_CreatedAt",
                table: "Transaction",
                columns: new[] { "DestinationWalletId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_InitiatedByUserId_IdempotencyKey",
                table: "Transaction",
                columns: new[] { "InitiatedByUserId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_ReferenceNumber",
                table: "Transaction",
                column: "ReferenceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_SourceWalletId_CreatedAt",
                table: "Transaction",
                columns: new[] { "SourceWalletId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntry_TransactionId_WalletId",
                table: "LedgerEntry",
                columns: new[] { "TransactionId", "WalletId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntry_WalletId_CreatedAt",
                table: "LedgerEntry",
                columns: new[] { "WalletId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Transaction_AspNetUsers_InitiatedByUserId",
                table: "Transaction",
                column: "InitiatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Transaction_AspNetUsers_InitiatedByUserId",
                table: "Transaction");

            migrationBuilder.DropTable(
                name: "LedgerEntry");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_DestinationWalletId_CreatedAt",
                table: "Transaction");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_InitiatedByUserId_IdempotencyKey",
                table: "Transaction");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_ReferenceNumber",
                table: "Transaction");

            migrationBuilder.DropIndex(
                name: "IX_Transaction_SourceWalletId_CreatedAt",
                table: "Transaction");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Wallet");

            migrationBuilder.DropColumn(
                name: "InitiatedByUserId",
                table: "Transaction");

            migrationBuilder.DropColumn(
                name: "RequestHash",
                table: "Transaction");

            migrationBuilder.AlterColumn<string>(
                name: "ReferenceNumber",
                table: "Transaction",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Transaction",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(250)",
                oldMaxLength: 250,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "Ledger",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    WalletId = table.Column<int>(type: "int", nullable: false),
                    AccountType = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ledger", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Ledger_Currency_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currency",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ledger_Wallet_WalletId",
                        column: x => x.WalletId,
                        principalTable: "Wallet",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_DestinationWalletId",
                table: "Transaction",
                column: "DestinationWalletId");

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_IdempotencyKey",
                table: "Transaction",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Transaction_SourceWalletId",
                table: "Transaction",
                column: "SourceWalletId");

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_CurrencyId",
                table: "Ledger",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_WalletId",
                table: "Ledger",
                column: "WalletId");
        }
    }
}
