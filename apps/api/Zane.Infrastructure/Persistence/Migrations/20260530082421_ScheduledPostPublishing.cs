using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zane.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ScheduledPostPublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "scheduled_publish_at",
                table: "posts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_posts_status_scheduled_publish_at",
                table: "posts",
                columns: new[] { "status", "scheduled_publish_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_posts_status_scheduled_publish_at",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "scheduled_publish_at",
                table: "posts");
        }
    }
}
