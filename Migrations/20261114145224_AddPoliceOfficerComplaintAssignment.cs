using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrimeTrackAI.Migrations
{
    /// <inheritdoc />
    public partial class AddPoliceOfficerComplaintAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AssignedPoliceOfficerId",
                table: "CrimeReports",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CrimeReports_AssignedPoliceOfficerId",
                table: "CrimeReports",
                column: "AssignedPoliceOfficerId");

            migrationBuilder.AddForeignKey(
                name: "FK_CrimeReports_PoliceOfficers_AssignedPoliceOfficerId",
                table: "CrimeReports",
                column: "AssignedPoliceOfficerId",
                principalTable: "PoliceOfficers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CrimeReports_PoliceOfficers_AssignedPoliceOfficerId",
                table: "CrimeReports");

            migrationBuilder.DropIndex(
                name: "IX_CrimeReports_AssignedPoliceOfficerId",
                table: "CrimeReports");

            migrationBuilder.DropColumn(
                name: "AssignedPoliceOfficerId",
                table: "CrimeReports");
        }
    }
}
