using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flenta.Infrastructure.Persistence.Banking.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramLinkReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PendingChatId",
                schema: "banking",
                table: "telegram_link_tokens",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PendingTelegramUserId",
                schema: "banking",
                table: "telegram_link_tokens",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PendingChatId",
                schema: "banking",
                table: "telegram_link_tokens");

            migrationBuilder.DropColumn(
                name: "PendingTelegramUserId",
                schema: "banking",
                table: "telegram_link_tokens");
        }
    }
}
