using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialBackEnd.Migrations
{
    /// <inheritdoc />
    public partial class AddModerationAndPrivacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDecidedByModerator",
                table: "Posts",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ModerationNote",
                table: "Posts",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActorPublicId",
                table: "Notifications",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CommunityId",
                table: "ContentReports",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ContentReports",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "IsDecidedByModerator",
                table: "Comments",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ModerationNote",
                table: "Comments",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "SystemStatuses",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAtUtc",
                value: new DateTime(2026, 12, 31, 11, 50, 38, 607, DateTimeKind.Utc).AddTicks(8499));

            migrationBuilder.CreateIndex(
                name: "IX_Posts_PublishedAtUtc",
                table: "Posts",
                column: "PublishedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ContentReports_Status",
                table: "ContentReports",
                column: "Status");

            // The feed is sorted by this date now, and older articles do not have it.
            migrationBuilder.Sql("UPDATE Posts SET PublishedAtUtc = CreatedAtUtc WHERE PublishedAtUtc IS NULL AND Status IN (1, 4)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Posts_PublishedAtUtc",
                table: "Posts");

            migrationBuilder.DropIndex(
                name: "IX_ContentReports_Status",
                table: "ContentReports");

            migrationBuilder.DropColumn(
                name: "IsDecidedByModerator",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "ModerationNote",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "ActorPublicId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ContentReports");

            migrationBuilder.DropColumn(
                name: "IsDecidedByModerator",
                table: "Comments");

            migrationBuilder.DropColumn(
                name: "ModerationNote",
                table: "Comments");

            migrationBuilder.AlterColumn<int>(
                name: "CommunityId",
                table: "ContentReports",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.UpdateData(
                table: "SystemStatuses",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAtUtc",
                value: new DateTime(2026, 12, 31, 11, 42, 18, 68, DateTimeKind.Utc).AddTicks(9342));
        }
    }
}
