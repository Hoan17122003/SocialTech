using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialBackEnd.Migrations
{
    /// <inheritdoc />
    public partial class LinkNotificationsToCommunity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CommunityId",
                table: "Notifications",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_CommunityId",
                table: "Notifications",
                column: "CommunityId");

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Communities_CommunityId",
                table: "Notifications",
                column: "CommunityId",
                principalTable: "Communities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Communities_CommunityId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_CommunityId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "CommunityId",
                table: "Notifications");
        }
    }
}
