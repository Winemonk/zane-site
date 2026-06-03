using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zane.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PostColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "column_id",
                table: "posts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_posts_column_id",
                table: "posts",
                column: "column_id");

            migrationBuilder.AddForeignKey(
                name: "FK_posts_columns_column_id",
                table: "posts",
                column: "column_id",
                principalTable: "columns",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_posts_columns_column_id",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_column_id",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "column_id",
                table: "posts");
        }
    }
}
