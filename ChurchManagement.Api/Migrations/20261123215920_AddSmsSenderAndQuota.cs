using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSmsSenderAndQuota : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SmsSenderApproved",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SmsSenderId",
                table: "Tenants",
                type: "nvarchar(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Segments",
                table: "SmsRecipients",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "SenderId",
                table: "SmsBroadcasts",
                type: "nvarchar(11)",
                maxLength: 11,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "AllowCustomSenderId",
                table: "Plans",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "MonthlySmsLimit",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_SmsSenderId",
                table: "Tenants",
                column: "SmsSenderId",
                unique: true,
                filter: "[SmsSenderId] IS NOT NULL AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tenants_SmsSenderId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SmsSenderApproved",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SmsSenderId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Segments",
                table: "SmsRecipients");

            migrationBuilder.DropColumn(
                name: "SenderId",
                table: "SmsBroadcasts");

            migrationBuilder.DropColumn(
                name: "AllowCustomSenderId",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MonthlySmsLimit",
                table: "Plans");
        }
    }
}
