using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBatchBanking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BankedAt",
                table: "GivingBatches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BankedBy",
                table: "GivingBatches",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "BankedOn",
                table: "GivingBatches",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankedReference",
                table: "GivingBatches",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BankedAt",
                table: "GivingBatches");

            migrationBuilder.DropColumn(
                name: "BankedBy",
                table: "GivingBatches");

            migrationBuilder.DropColumn(
                name: "BankedOn",
                table: "GivingBatches");

            migrationBuilder.DropColumn(
                name: "BankedReference",
                table: "GivingBatches");
        }
    }
}
