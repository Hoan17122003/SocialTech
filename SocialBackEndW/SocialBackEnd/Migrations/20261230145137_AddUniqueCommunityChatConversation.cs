using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialBackEnd.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueCommunityChatConversation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "SystemStatuses",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAtUtc",
                value: new DateTime(2026, 12, 30, 14, 51, 36, 962, DateTimeKind.Utc).AddTicks(6581));

            // MySQL refuses to drop the index a foreign key uses, so the replacement must exist first.
            migrationBuilder.CreateIndex(
                name: "UX_ChatConversations_CommunityId",
                table: "ChatConversations",
                column: "CommunityId",
                unique: true);

            migrationBuilder.DropIndex(
                name: "IX_ChatConversations_CommunityId",
                table: "ChatConversations");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "SystemStatuses",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAtUtc",
                value: new DateTime(2026, 11, 8, 15, 9, 40, 574, DateTimeKind.Utc).AddTicks(8696));

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_CommunityId",
                table: "ChatConversations",
                column: "CommunityId");

            migrationBuilder.DropIndex(
                name: "UX_ChatConversations_CommunityId",
                table: "ChatConversations");
        }
    }
}
