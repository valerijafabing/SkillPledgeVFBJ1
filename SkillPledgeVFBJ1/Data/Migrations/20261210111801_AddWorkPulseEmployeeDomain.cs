using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillPledgeVFBJ1.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkPulseEmployeeDomain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeProfiles_AspNetUsers_UserId",
                table: "EmployeeProfiles");
            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequests_EmployeeProfiles_EmployeeProfileId",
                table: "LeaveRequests");
            migrationBuilder.DropForeignKey(
                name: "FK_WorkLogs_EmployeeProfiles_EmployeeProfileId",
                table: "WorkLogs");

            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Departments", x => x.Id));

            migrationBuilder.CreateTable(
                name: "LeaveTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    DeductsFromVacation = table.Column<bool>(type: "bit", nullable: false),
                    RequiresApproval = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table => table.PrimaryKey("PK_LeaveTypes", x => x.Id));

            migrationBuilder.CreateIndex(
                name: "IX_Departments_Name",
                table: "Departments",
                column: "Name",
                unique: true);
            migrationBuilder.CreateIndex(
                name: "IX_LeaveTypes_Name",
                table: "LeaveTypes",
                column: "Name",
                unique: true);

            migrationBuilder.InsertData(
                table: "Departments",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { 1, "ENG", "Software Engineering" },
                    { 2, "FIN", "Finance & HR" }
                });
            migrationBuilder.InsertData(
                table: "LeaveTypes",
                columns: new[] { "Id", "DeductsFromVacation", "Name", "RequiresApproval" },
                values: new object[,]
                {
                    { 1, true, "Paid Annual Vacation", true },
                    { 2, false, "Sick Leave", true },
                    { 3, false, "Paid Personal Leave", true },
                    { 4, false, "Unpaid Leave", true }
                });

            migrationBuilder.Sql(
                """
                ;WITH LegacyDepartments AS (
                    SELECT DISTINCT profile.[Department] AS [Name]
                    FROM [EmployeeProfiles] AS profile
                    WHERE NOT EXISTS (
                        SELECT 1 FROM [Departments] AS department
                        WHERE department.[Name] = profile.[Department])
                ),
                NumberedDepartments AS (
                    SELECT [Name], ROW_NUMBER() OVER (ORDER BY [Name]) AS [RowNumber]
                    FROM LegacyDepartments
                )
                INSERT INTO [Departments] ([Name], [Code])
                SELECT [Name],
                    'L' + RIGHT('000000000' + CONVERT(varchar(9),
                        [RowNumber]), 9)
                FROM NumberedDepartments;
                """);

            migrationBuilder.RenameTable(
                name: "EmployeeProfiles",
                newName: "Employees");
            migrationBuilder.RenameIndex(
                name: "IX_EmployeeProfiles_OIB",
                table: "Employees",
                newName: "IX_Employees_OIB");
            migrationBuilder.RenameIndex(
                name: "IX_EmployeeProfiles_UserId",
                table: "Employees",
                newName: "IX_Employees_UserId");
            migrationBuilder.RenameColumn(
                name: "EmployeeProfileId",
                table: "WorkLogs",
                newName: "EmployeeId");
            migrationBuilder.RenameIndex(
                name: "IX_WorkLogs_EmployeeProfileId",
                table: "WorkLogs",
                newName: "IX_WorkLogs_EmployeeId");
            migrationBuilder.RenameColumn(
                name: "EmployeeProfileId",
                table: "LeaveRequests",
                newName: "EmployeeId");
            migrationBuilder.RenameIndex(
                name: "IX_LeaveRequests_EmployeeProfileId",
                table: "LeaveRequests",
                newName: "IX_LeaveRequests_EmployeeId");
            migrationBuilder.RenameColumn(
                name: "TotalLeaveDays",
                table: "Employees",
                newName: "TotalVacationDays");

            migrationBuilder.Sql(
                "EXEC sp_rename N'[dbo].[Employees].[PK_EmployeeProfiles]', N'PK_Employees', N'OBJECT';");

            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "Employees",
                type: "int",
                nullable: true);
            migrationBuilder.AddColumn<int>(
                name: "LeaveTypeId",
                table: "LeaveRequests",
                type: "int",
                nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "LeaveRequests",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE employee
                SET [DepartmentId] = department.[Id]
                FROM [Employees] AS employee
                INNER JOIN [Departments] AS department
                    ON department.[Name] = employee.[Department];

                UPDATE [LeaveRequests]
                SET [LeaveTypeId] = 1;
                """);

            migrationBuilder.AlterColumn<int>(
                name: "DepartmentId",
                table: "Employees",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
            migrationBuilder.AlterColumn<int>(
                name: "LeaveTypeId",
                table: "LeaveRequests",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
            migrationBuilder.DropColumn(
                name: "Department",
                table: "Employees");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_DepartmentId",
                table: "Employees",
                column: "DepartmentId");
            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_LeaveTypeId",
                table: "LeaveRequests",
                column: "LeaveTypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_AspNetUsers_UserId",
                table: "Employees",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Departments_DepartmentId",
                table: "Employees",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequests_Employees_EmployeeId",
                table: "LeaveRequests",
                column: "EmployeeId",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequests_LeaveTypes_LeaveTypeId",
                table: "LeaveRequests",
                column: "LeaveTypeId",
                principalTable: "LeaveTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "FK_WorkLogs_Employees_EmployeeId",
                table: "WorkLogs",
                column: "EmployeeId",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Employees_AspNetUsers_UserId",
                table: "Employees");
            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Departments_DepartmentId",
                table: "Employees");
            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequests_Employees_EmployeeId",
                table: "LeaveRequests");
            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequests_LeaveTypes_LeaveTypeId",
                table: "LeaveRequests");
            migrationBuilder.DropForeignKey(
                name: "FK_WorkLogs_Employees_EmployeeId",
                table: "WorkLogs");

            migrationBuilder.DropIndex(
                name: "IX_Employees_DepartmentId",
                table: "Employees");
            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_LeaveTypeId",
                table: "LeaveRequests");
            migrationBuilder.DropColumn(
                name: "Reason",
                table: "LeaveRequests");
            migrationBuilder.DropColumn(
                name: "LeaveTypeId",
                table: "LeaveRequests");

            migrationBuilder.AddColumn<string>(
                name: "Department",
                table: "Employees",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);
            migrationBuilder.Sql(
                """
                UPDATE employee
                SET [Department] = department.[Name]
                FROM [Employees] AS employee
                INNER JOIN [Departments] AS department
                    ON department.[Id] = employee.[DepartmentId];
                """);
            migrationBuilder.AlterColumn<string>(
                name: "Department",
                table: "Employees",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(80)",
                oldMaxLength: 80,
                oldNullable: true);
            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Employees");

            migrationBuilder.RenameColumn(
                name: "TotalVacationDays",
                table: "Employees",
                newName: "TotalLeaveDays");
            migrationBuilder.Sql(
                "EXEC sp_rename N'[dbo].[Employees].[PK_Employees]', N'PK_EmployeeProfiles', N'OBJECT';");
            migrationBuilder.RenameColumn(
                name: "EmployeeId",
                table: "WorkLogs",
                newName: "EmployeeProfileId");
            migrationBuilder.RenameIndex(
                name: "IX_WorkLogs_EmployeeId",
                table: "WorkLogs",
                newName: "IX_WorkLogs_EmployeeProfileId");
            migrationBuilder.RenameColumn(
                name: "EmployeeId",
                table: "LeaveRequests",
                newName: "EmployeeProfileId");
            migrationBuilder.RenameIndex(
                name: "IX_LeaveRequests_EmployeeId",
                table: "LeaveRequests",
                newName: "IX_LeaveRequests_EmployeeProfileId");
            migrationBuilder.RenameIndex(
                name: "IX_Employees_OIB",
                table: "Employees",
                newName: "IX_EmployeeProfiles_OIB");
            migrationBuilder.RenameIndex(
                name: "IX_Employees_UserId",
                table: "Employees",
                newName: "IX_EmployeeProfiles_UserId");
            migrationBuilder.RenameTable(
                name: "Employees",
                newName: "EmployeeProfiles");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeProfiles_AspNetUsers_UserId",
                table: "EmployeeProfiles",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequests_EmployeeProfiles_EmployeeProfileId",
                table: "LeaveRequests",
                column: "EmployeeProfileId",
                principalTable: "EmployeeProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(
                name: "FK_WorkLogs_EmployeeProfiles_EmployeeProfileId",
                table: "WorkLogs",
                column: "EmployeeProfileId",
                principalTable: "EmployeeProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.DropTable(name: "LeaveTypes");
            migrationBuilder.DropTable(name: "Departments");
        }
    }
}
