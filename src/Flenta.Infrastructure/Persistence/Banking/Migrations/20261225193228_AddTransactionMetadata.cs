using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flenta.Infrastructure.Persistence.Banking.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CardId",
                schema: "banking",
                table: "transactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "banking",
                table: "transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Merchant",
                schema: "banking",
                table: "transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                schema: "banking",
                table: "transactions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CardId",
                schema: "banking",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "banking",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "Merchant",
                schema: "banking",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "Reference",
                schema: "banking",
                table: "transactions");
        }
    }
}
