using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialBackEnd.Migrations
{
    /// <inheritdoc />
    public partial class ConvertPropertyConvertstationKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Reactions_User_Post_ReactType",
                table: "Reactions");

            migrationBuilder.DropIndex(
                name: "IX_ChatConversations_DirectUserLowId_DirectUserHighId",
                table: "ChatConversations");

            migrationBuilder.AlterColumn<Guid>(
                name: "ConversationKey",
                table: "ChatConversations",
                type: "char(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(128)",
                oldMaxLength: 128);

            migrationBuilder.UpdateData(
                table: "SystemStatuses",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAtUtc",
                value: new DateTime(2026, 11, 8, 15, 9, 40, 574, DateTimeKind.Utc).AddTicks(8696));

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_DirectUserLowId_DirectUserHighId",
                table: "ChatConversations",
                columns: new[] { "DirectUserLowId", "DirectUserHighId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ChatConversations_Communities_CommunityId",
                table: "ChatConversations",
                column: "CommunityId",
                principalTable: "Communities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChatConversations_Communities_CommunityId",
                table: "ChatConversations");

            migrationBuilder.DropIndex(
                name: "IX_ChatConversations_DirectUserLowId_DirectUserHighId",
                table: "ChatConversations");

            migrationBuilder.AlterColumn<string>(
                name: "ConversationKey",
                table: "ChatConversations",
                type: "varchar(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "char(128)",
                oldMaxLength: 128);

            migrationBuilder.UpdateData(
                table: "SystemStatuses",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAtUtc",
                value: new DateTime(2026, 9, 4, 16, 13, 15, 957, DateTimeKind.Utc).AddTicks(7648));

            migrationBuilder.AddCheckConstraint(
                name: "CK_Reactions_User_Post_ReactType",
                table: "Reactions",
                sql: "`UserId` IS NOT NULL AND `PostId` IS NOT NULL AND `ReactTypeId` IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_DirectUserLowId_DirectUserHighId",
                table: "ChatConversations",
                columns: new[] { "DirectUserLowId", "DirectUserHighId" });
        }
    }
}
