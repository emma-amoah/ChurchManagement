using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_Tenants_TenantId",
                table: "AspNetUsers",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AttendanceRecords_Tenants_TenantId",
                table: "AttendanceRecords",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ChurchProfiles_Tenants_TenantId",
                table: "ChurchProfiles",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Events_Tenants_TenantId",
                table: "Events",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Gatherings_Tenants_TenantId",
                table: "Gatherings",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GivingBatches_Tenants_TenantId",
                table: "GivingBatches",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GivingRecords_Tenants_TenantId",
                table: "GivingRecords",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GivingTypes_Tenants_TenantId",
                table: "GivingTypes",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Households_Tenants_TenantId",
                table: "Households",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Members_Tenants_TenantId",
                table: "Members",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MembershipStatusHistory_Tenants_TenantId",
                table: "MembershipStatusHistory",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Ministries_Tenants_TenantId",
                table: "Ministries",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MinistryMembers_Tenants_TenantId",
                table: "MinistryMembers",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SmsBroadcasts_Tenants_TenantId",
                table: "SmsBroadcasts",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SmsRecipients_Tenants_TenantId",
                table: "SmsRecipients",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_Tenants_TenantId",
                table: "AspNetUsers");

            migrationBuilder.DropForeignKey(
                name: "FK_AttendanceRecords_Tenants_TenantId",
                table: "AttendanceRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_ChurchProfiles_Tenants_TenantId",
                table: "ChurchProfiles");

            migrationBuilder.DropForeignKey(
                name: "FK_Events_Tenants_TenantId",
                table: "Events");

            migrationBuilder.DropForeignKey(
                name: "FK_Gatherings_Tenants_TenantId",
                table: "Gatherings");

            migrationBuilder.DropForeignKey(
                name: "FK_GivingBatches_Tenants_TenantId",
                table: "GivingBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_GivingRecords_Tenants_TenantId",
                table: "GivingRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_GivingTypes_Tenants_TenantId",
                table: "GivingTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_Households_Tenants_TenantId",
                table: "Households");

            migrationBuilder.DropForeignKey(
                name: "FK_Members_Tenants_TenantId",
                table: "Members");

            migrationBuilder.DropForeignKey(
                name: "FK_MembershipStatusHistory_Tenants_TenantId",
                table: "MembershipStatusHistory");

            migrationBuilder.DropForeignKey(
                name: "FK_Ministries_Tenants_TenantId",
                table: "Ministries");

            migrationBuilder.DropForeignKey(
                name: "FK_MinistryMembers_Tenants_TenantId",
                table: "MinistryMembers");

            migrationBuilder.DropForeignKey(
                name: "FK_SmsBroadcasts_Tenants_TenantId",
                table: "SmsBroadcasts");

            migrationBuilder.DropForeignKey(
                name: "FK_SmsRecipients_Tenants_TenantId",
                table: "SmsRecipients");
        }
    }
}
