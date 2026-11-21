using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddActivityLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ministries_Name",
                table: "Ministries");

            migrationBuilder.DropIndex(
                name: "IX_Members_Email",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Households_Name",
                table: "Households");

            migrationBuilder.DropIndex(
                name: "IX_GivingTypes_Name",
                table: "GivingTypes");

            migrationBuilder.DropIndex(
                name: "IX_Gatherings_Date_Type_Title",
                table: "Gatherings");

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "SmsRecipients",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "SmsBroadcasts",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "MinistryMembers",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Ministries",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "MembershipStatusHistory",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Members",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Households",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "GivingTypes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "GivingRecords",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "GivingBatches",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Gatherings",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Events",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "ChurchProfiles",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "AttendanceRecords",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "AspNetUsers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SmsRecipients_TenantId",
                table: "SmsRecipients",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_SmsBroadcasts_TenantId",
                table: "SmsBroadcasts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_MinistryMembers_TenantId",
                table: "MinistryMembers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Ministries_TenantId",
                table: "Ministries",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Ministries_TenantId_Name",
                table: "Ministries",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipStatusHistory_TenantId",
                table: "MembershipStatusHistory",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Members_TenantId",
                table: "Members",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Members_TenantId_Email",
                table: "Members",
                columns: new[] { "TenantId", "Email" },
                unique: true,
                filter: "[Email] IS NOT NULL AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Households_TenantId",
                table: "Households",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Households_TenantId_Name",
                table: "Households",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_GivingTypes_TenantId",
                table: "GivingTypes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_GivingTypes_TenantId_Name",
                table: "GivingTypes",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_GivingRecords_TenantId",
                table: "GivingRecords",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_GivingBatches_TenantId",
                table: "GivingBatches",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Gatherings_TenantId",
                table: "Gatherings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Gatherings_TenantId_Date_Type_Title",
                table: "Gatherings",
                columns: new[] { "TenantId", "Date", "Type", "Title" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Events_TenantId",
                table: "Events",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ChurchProfiles_TenantId",
                table: "ChurchProfiles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_TenantId",
                table: "AttendanceRecords",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_TenantId",
                table: "AspNetUsers",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SmsRecipients_TenantId",
                table: "SmsRecipients");

            migrationBuilder.DropIndex(
                name: "IX_SmsBroadcasts_TenantId",
                table: "SmsBroadcasts");

            migrationBuilder.DropIndex(
                name: "IX_MinistryMembers_TenantId",
                table: "MinistryMembers");

            migrationBuilder.DropIndex(
                name: "IX_Ministries_TenantId",
                table: "Ministries");

            migrationBuilder.DropIndex(
                name: "IX_Ministries_TenantId_Name",
                table: "Ministries");

            migrationBuilder.DropIndex(
                name: "IX_MembershipStatusHistory_TenantId",
                table: "MembershipStatusHistory");

            migrationBuilder.DropIndex(
                name: "IX_Members_TenantId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Members_TenantId_Email",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Households_TenantId",
                table: "Households");

            migrationBuilder.DropIndex(
                name: "IX_Households_TenantId_Name",
                table: "Households");

            migrationBuilder.DropIndex(
                name: "IX_GivingTypes_TenantId",
                table: "GivingTypes");

            migrationBuilder.DropIndex(
                name: "IX_GivingTypes_TenantId_Name",
                table: "GivingTypes");

            migrationBuilder.DropIndex(
                name: "IX_GivingRecords_TenantId",
                table: "GivingRecords");

            migrationBuilder.DropIndex(
                name: "IX_GivingBatches_TenantId",
                table: "GivingBatches");

            migrationBuilder.DropIndex(
                name: "IX_Gatherings_TenantId",
                table: "Gatherings");

            migrationBuilder.DropIndex(
                name: "IX_Gatherings_TenantId_Date_Type_Title",
                table: "Gatherings");

            migrationBuilder.DropIndex(
                name: "IX_Events_TenantId",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_ChurchProfiles_TenantId",
                table: "ChurchProfiles");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceRecords_TenantId",
                table: "AttendanceRecords");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_TenantId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "SmsRecipients");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "SmsBroadcasts");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "MinistryMembers");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Ministries");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "MembershipStatusHistory");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Households");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "GivingTypes");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "GivingRecords");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "GivingBatches");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Gatherings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "ChurchProfiles");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "AttendanceRecords");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "IX_Ministries_Name",
                table: "Ministries",
                column: "Name",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Members_Email",
                table: "Members",
                column: "Email",
                unique: true,
                filter: "[Email] IS NOT NULL AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Households_Name",
                table: "Households",
                column: "Name",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_GivingTypes_Name",
                table: "GivingTypes",
                column: "Name",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Gatherings_Date_Type_Title",
                table: "Gatherings",
                columns: new[] { "Date", "Type", "Title" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }
    }
}
