using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImageEnhancement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EnhancedAt",
                table: "PropertyImages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EnhancementError",
                table: "PropertyImages",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EnhancementStatus",
                table: "PropertyImages",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Queued");

            migrationBuilder.AddColumn<string>(
                name: "ProcessedStorageKey",
                table: "PropertyImages",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EnhancedAt",
                table: "PropertyImages");

            migrationBuilder.DropColumn(
                name: "EnhancementError",
                table: "PropertyImages");

            migrationBuilder.DropColumn(
                name: "EnhancementStatus",
                table: "PropertyImages");

            migrationBuilder.DropColumn(
                name: "ProcessedStorageKey",
                table: "PropertyImages");
        }
    }
}
