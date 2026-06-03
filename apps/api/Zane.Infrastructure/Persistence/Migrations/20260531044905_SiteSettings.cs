using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zane.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SiteSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "site_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    site_description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    logo_media_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_og_media_id = table.Column<Guid>(type: "uuid", nullable: true),
                    footer_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    copyright_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    social_links_json = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_site_settings", x => x.id);
                    table.ForeignKey(
                        name: "FK_site_settings_media_assets_default_og_media_id",
                        column: x => x.default_og_media_id,
                        principalTable: "media_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_site_settings_media_assets_logo_media_id",
                        column: x => x.logo_media_id,
                        principalTable: "media_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_site_settings_default_og_media_id",
                table: "site_settings",
                column: "default_og_media_id");

            migrationBuilder.CreateIndex(
                name: "IX_site_settings_logo_media_id",
                table: "site_settings",
                column: "logo_media_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "site_settings");
        }
    }
}
