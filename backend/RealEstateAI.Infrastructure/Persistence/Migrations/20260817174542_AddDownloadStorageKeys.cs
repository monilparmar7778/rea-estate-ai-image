using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDownloadStorageKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FileStorageKey",
                table: "MarketingAssets",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StorageKey",
                table: "ContentItems",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FileStorageKey",
                table: "MarketingAssets");

            migrationBuilder.DropColumn(
                name: "StorageKey",
                table: "ContentItems");
        }
    }
}
