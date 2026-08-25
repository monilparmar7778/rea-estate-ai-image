using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteAnalyzer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "WebsiteAnalysisId",
                table: "AiGenerations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebsiteAnalyses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ErrorMessage = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    BusinessName = table.Column<string>(type: "text", nullable: true),
                    Industry = table.Column<string>(type: "text", nullable: true),
                    Services = table.Column<string>(type: "text", nullable: true),
                    Locations = table.Column<string>(type: "text", nullable: true),
                    TargetAudience = table.Column<string>(type: "text", nullable: true),
                    MainProblems = table.Column<string>(type: "text", nullable: true),
                    ValuePropositions = table.Column<string>(type: "text", nullable: true),
                    Offers = table.Column<string>(type: "text", nullable: true),
                    BrandPositioning = table.Column<string>(type: "text", nullable: true),
                    ToneOfVoice = table.Column<string>(type: "text", nullable: true),
                    ContentThemes = table.Column<string>(type: "text", nullable: true),
                    ContentGaps = table.Column<string>(type: "text", nullable: true),
                    ContactInfo = table.Column<string>(type: "text", nullable: true),
                    SocialLinks = table.Column<string>(type: "text", nullable: true),
                    ImportantPages = table.Column<string>(type: "text", nullable: true),
                    PropertyInformation = table.Column<string>(type: "text", nullable: true),
                    RecommendedLanguage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ExtractedText = table.Column<string>(type: "text", nullable: true),
                    PagesAnalyzed = table.Column<int>(type: "integer", nullable: false),
                    AnalyzedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsiteAnalyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteAnalyses_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContentIdeas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WebsiteAnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    WhyThisIdea = table.Column<string>(type: "text", nullable: false),
                    Format = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TargetAudience = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Hook = table.Column<string>(type: "text", nullable: false),
                    ShortDescription = table.Column<string>(type: "text", nullable: false),
                    SuggestedLanguage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Cta = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentIdeas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentIdeas_WebsiteAnalyses_WebsiteAnalysisId",
                        column: x => x.WebsiteAnalysisId,
                        principalTable: "WebsiteAnalyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IdeaContents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentIdeaId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Format = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Language = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ErrorMessage = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RefinedFromId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdeaContents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IdeaContents_ContentIdeas_ContentIdeaId",
                        column: x => x.ContentIdeaId,
                        principalTable: "ContentIdeas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContentIdeas_OrganizationId",
                table: "ContentIdeas",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentIdeas_WebsiteAnalysisId_DisplayOrder",
                table: "ContentIdeas",
                columns: new[] { "WebsiteAnalysisId", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_IdeaContents_ContentIdeaId",
                table: "IdeaContents",
                column: "ContentIdeaId");

            migrationBuilder.CreateIndex(
                name: "IX_IdeaContents_OrganizationId",
                table: "IdeaContents",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAnalyses_ExpiresAt",
                table: "WebsiteAnalyses",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAnalyses_OrganizationId",
                table: "WebsiteAnalyses",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAnalyses_OrganizationId_Url",
                table: "WebsiteAnalyses",
                columns: new[] { "OrganizationId", "Url" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdeaContents");

            migrationBuilder.DropTable(
                name: "ContentIdeas");

            migrationBuilder.DropTable(
                name: "WebsiteAnalyses");

            migrationBuilder.DropColumn(
                name: "WebsiteAnalysisId",
                table: "AiGenerations");
        }
    }
}
