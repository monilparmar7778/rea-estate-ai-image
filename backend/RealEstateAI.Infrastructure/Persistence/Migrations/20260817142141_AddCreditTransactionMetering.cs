using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCreditTransactionMetering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DurationMs",
                table: "CreditTransactions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "CreditTransactions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Model",
                table: "CreditTransactions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "CreditTransactions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DurationMs",
                table: "CreditTransactions");

            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "CreditTransactions");

            migrationBuilder.DropColumn(
                name: "Model",
                table: "CreditTransactions");

            migrationBuilder.DropColumn(
                name: "Provider",
                table: "CreditTransactions");
        }
    }
}
