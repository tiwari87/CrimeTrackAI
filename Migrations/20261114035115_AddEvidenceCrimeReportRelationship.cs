using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrimeTrackAI.Migrations
{
    /// <inheritdoc />
    public partial class AddEvidenceCrimeReportRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Evidences_CrimeReportId",
                table: "Evidences",
                column: "CrimeReportId");

            migrationBuilder.AddForeignKey(
                name: "FK_Evidences_CrimeReports_CrimeReportId",
                table: "Evidences",
                column: "CrimeReportId",
                principalTable: "CrimeReports",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Evidences_CrimeReports_CrimeReportId",
                table: "Evidences");

            migrationBuilder.DropIndex(
                name: "IX_Evidences_CrimeReportId",
                table: "Evidences");
        }
    }
}
