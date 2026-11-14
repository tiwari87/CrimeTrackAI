using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrimeTrackAI.Migrations
{
    /// <inheritdoc />
    public partial class AddPoliceOfficerIdentityRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "PoliceOfficers",
                type: "nvarchar(450)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_PoliceOfficers_UserId",
                table: "PoliceOfficers",
                column: "UserId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PoliceOfficers_AspNetUsers_UserId",
                table: "PoliceOfficers",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PoliceOfficers_AspNetUsers_UserId",
                table: "PoliceOfficers");

            migrationBuilder.DropIndex(
                name: "IX_PoliceOfficers_UserId",
                table: "PoliceOfficers");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "PoliceOfficers");
        }
    }
}
