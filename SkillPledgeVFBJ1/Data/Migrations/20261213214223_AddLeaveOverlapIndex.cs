using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillPledgeVFBJ1.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveOverlapIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_Status_StartDate_EndDate",
                table: "LeaveRequests",
                columns: new[] { "Status", "StartDate", "EndDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_Status_StartDate_EndDate",
                table: "LeaveRequests");
        }
    }
}
