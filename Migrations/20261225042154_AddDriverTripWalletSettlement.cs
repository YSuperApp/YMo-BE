using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverTripWalletSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWallet_Balances",
                table: "DriverWallet");

            migrationBuilder.AddColumn<long>(
                name: "Sequence",
                table: "DriverWalletTransaction",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            // Preserve the pre-migration timestamp/UUID order for existing history.
            migrationBuilder.Sql("""
                WITH ordered AS (
                    SELECT "Id", row_number() OVER (ORDER BY "CreatedAt", "Id") AS position
                    FROM "DriverWalletTransaction"
                )
                UPDATE "DriverWalletTransaction" entry SET "Sequence" = ordered.position
                FROM ordered WHERE entry."Id" = ordered."Id";
                SELECT setval(pg_get_serial_sequence('"DriverWalletTransaction"', 'Sequence'),
                    COALESCE((SELECT max("Sequence") FROM "DriverWalletTransaction"), 0) + 1, false);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTransaction_Sequence",
                table: "DriverWalletTransaction",
                column: "Sequence",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction",
                sql: "\"Type\" BETWEEN 1 AND 5 AND \"Amount\" > 0 AND \"HeldBalanceAfter\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWallet_Balances",
                table: "DriverWallet",
                sql: "\"HeldBalance\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $guard$ BEGIN
                    IF EXISTS (SELECT 1 FROM "DriverWallet" WHERE "Balance" < 0)
                       OR EXISTS (SELECT 1 FROM "DriverWalletTransaction" WHERE "BalanceAfter" < 0) THEN
                        RAISE EXCEPTION 'Cannot downgrade wallet settlement while negative balances or ledger snapshots exist.'
                            USING ERRCODE = '23514';
                    END IF;
                END; $guard$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_DriverWalletTransaction_Sequence",
                table: "DriverWalletTransaction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWallet_Balances",
                table: "DriverWallet");

            migrationBuilder.DropColumn(
                name: "Sequence",
                table: "DriverWalletTransaction");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction",
                sql: "\"Type\" BETWEEN 1 AND 5 AND \"Amount\" > 0 AND \"BalanceAfter\" >= 0 AND \"HeldBalanceAfter\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWallet_Balances",
                table: "DriverWallet",
                sql: "\"Balance\" >= 0 AND \"HeldBalance\" >= 0");
        }
    }
}
