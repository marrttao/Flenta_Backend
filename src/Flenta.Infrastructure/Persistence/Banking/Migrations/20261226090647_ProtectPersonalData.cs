using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Flenta.Infrastructure.Persistence.Banking.Migrations
{
    /// <inheritdoc />
    public partial class ProtectPersonalData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SQL has no access to the application key, so existing plaintext cannot be encrypted here.
            // Stop instead of silently discarding what clients entered.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM kyc.personal_details) THEN
                        RAISE EXCEPTION 'kyc.personal_details contains unencrypted rows. Export or delete them, then run this migration again.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "DateOfIssue",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.DropColumn(
                name: "DocumentNumber",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.DropColumn(
                name: "DocumentType",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.DropColumn(
                name: "FullName",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.DropColumn(
                name: "IssuingAuthority",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.DropColumn(
                name: "TaxNumber",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.AddColumn<string>(
                name: "Ciphertext",
                schema: "kyc",
                table: "personal_details",
                type: "character varying(8192)",
                maxLength: 8192,
                nullable: false);

            migrationBuilder.Sql("""
                DO $$ DECLARE table_name text; client_role text; BEGIN
                    FOREACH table_name IN ARRAY ARRAY['kyc.personal_details','banking.telegram_links','banking.telegram_link_tokens',
                        'banking.telegram_processed_updates','banking.telegram_password_recoveries'] LOOP
                        EXECUTE format('ALTER TABLE %s ENABLE ROW LEVEL SECURITY',table_name);
                        EXECUTE format('REVOKE ALL ON %s FROM PUBLIC',table_name);
                        FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
                            IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname=client_role) THEN
                                EXECUTE format('REVOKE ALL ON %s FROM %I',table_name,client_role);
                            END IF;
                        END LOOP;
                    END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Row level security stays on. Encrypted details cannot be turned back into columns.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS(SELECT 1 FROM kyc.personal_details) THEN
                        RAISE EXCEPTION 'Rollback would discard encrypted personal details.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "Ciphertext",
                schema: "kyc",
                table: "personal_details");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DateOfIssue",
                schema: "kyc",
                table: "personal_details",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<string>(
                name: "DocumentNumber",
                schema: "kyc",
                table: "personal_details",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DocumentType",
                schema: "kyc",
                table: "personal_details",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "FullName",
                schema: "kyc",
                table: "personal_details",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "IssuingAuthority",
                schema: "kyc",
                table: "personal_details",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TaxNumber",
                schema: "kyc",
                table: "personal_details",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");
        }
    }
}
