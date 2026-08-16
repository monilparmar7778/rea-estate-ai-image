using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPropertyImageStorageKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StorageKey",
                table: "PropertyImages",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StorageKey",
                table: "PropertyImages");
        }
    }
}
