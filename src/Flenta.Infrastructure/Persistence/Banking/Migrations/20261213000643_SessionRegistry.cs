using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flenta.Infrastructure.Persistence.Banking.Migrations
{
    /// <inheritdoc />
    public partial class SessionRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "login_sessions",
                schema: "banking",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Device = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    LastActive = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revoked = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_login_sessions", x => new { x.OwnerId, x.Id });
                });

            migrationBuilder.Sql("""
                ALTER TABLE banking.login_sessions ENABLE ROW LEVEL SECURITY;
                REVOKE ALL ON banking.login_sessions FROM PUBLIC;
                DO $permissions$ DECLARE client_role text; BEGIN
                    FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
                        IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname = client_role) THEN
                            EXECUTE format('REVOKE ALL ON banking.login_sessions FROM %I', client_role);
                        END IF;
                    END LOOP;
                END $permissions$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "login_sessions",
                schema: "banking");
        }
    }
}
