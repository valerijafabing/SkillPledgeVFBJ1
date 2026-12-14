using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class DashboardQueryServiceTests
{
    [Fact]
    public async Task Employee_dashboard_projects_required_data_and_domain_summaries()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"DashboardQueryTests_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var department = new Department { Id = 1, Name = "Engineering", Code = "ENG" };
        var otherDepartment = new Department { Id = 2, Name = "Design", Code = "DSN" };
        var employee = CreateEmployee("employee-1", "Test", "Employee", department.Id);
        var colleague = CreateEmployee("employee-2", "Other", "Employee", department.Id);
        var employeeOutsideDepartment = CreateEmployee("employee-3", "Private", "Employee", otherDepartment.Id);
        context.Departments.AddRange(department, otherDepartment);
        context.Users.AddRange(
            CreateUser("employee-1"),
            CreateUser("employee-2"),
            CreateUser("employee-3"));
        context.Employees.AddRange(employee, colleague, employeeOutsideDepartment);
        var leaveType = new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        };
        context.LeaveTypes.Add(leaveType);
        context.WorkLogs.AddRange(
            CreateWorkLog(employee.Id, new TimeOnly(8, 0), new TimeOnly(13, 0)),
            CreateWorkLog(employee.Id, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            CreateWorkLog(employeeOutsideDepartment.Id, new TimeOnly(8, 0), new TimeOnly(18, 0)));
        context.LeaveRequests.AddRange(
            CreateLeave(employee.Id, leaveType.Id, new DateOnly(2026, 1, 5), LeaveStatus.Approved),
            CreateLeave(employee.Id, leaveType.Id, new DateOnly(2026, 1, 12), LeaveStatus.Pending),
            CreateLeave(colleague.Id, leaveType.Id, new DateOnly(2026, 1, 5), LeaveStatus.Pending),
            CreateLeave(colleague.Id, leaveType.Id, new DateOnly(2026, 1, 12), LeaveStatus.Approved),
            CreateLeave(employeeOutsideDepartment.Id, leaveType.Id, new DateOnly(2026, 1, 5), LeaveStatus.Pending));
        await context.SaveChangesAsync();

        var service = new DashboardQueryService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 8, 12, 0, 0, TimeSpan.Zero)));
        var model = await service.GetEmployeeDashboardAsync(employee.Id);

        Assert.NotNull(model);
        Assert.IsType<DashboardEmployeeViewModel>(model.Employee);
        Assert.Equal(9, model.TotalWorkedHours);
        Assert.Equal(1, model.TotalOvertimeHours);
        Assert.Equal(9, model.WeeklyWorkedHours);
        Assert.Equal(9, model.MonthlyWorkedHours);
        Assert.Equal(1, model.YearToDateOvertimeHours);
        Assert.Equal(19, model.LeaveBalance.RemainingDays);
        Assert.Equal(1, model.PendingLeaveDays);
        Assert.Empty(model.UpcomingApprovedLeave);
        Assert.Equal(2, model.WorkLogs.Count);
        Assert.Contains(model.LeaveRequests, request => request.HasDepartmentOverlap);

        var managerHome = await service.GetManagerHomeAsync(employee.Id, department.Id);
        Assert.NotNull(managerHome);
        Assert.Equal(2, managerHome.PendingLeaveApprovals.Count);
        Assert.Equal(2, managerHome.EmployeeCount);
        Assert.DoesNotContain(managerHome.Employees, item => item.Id == employeeOutsideDepartment.Id);
        Assert.Equal(1, managerHome.UpcomingAbsenceCount);
        Assert.Equal(4, managerHome.LeaveRequestCountsByType.Sum());
        Assert.Equal(8, managerHome.MonthlyRegularHours);
        Assert.Equal(1, managerHome.MonthlyOvertimeHours);
        Assert.Null(await service.GetManagerHomeAsync(employeeOutsideDepartment.Id, department.Id));
    }

    private static Employee CreateEmployee(
        string userId,
        string firstName,
        string lastName,
        int departmentId) =>
        new()
        {
            Id = userId[^1] - '0',
            UserId = userId,
            FirstName = firstName,
            LastName = lastName,
            OIB = $"{userId[^1]}2345678901",
            DepartmentId = departmentId
        };

    private static IdentityUser CreateUser(string id) =>
        new()
        {
            Id = id,
            UserName = $"{id}@example.test",
            NormalizedUserName = $"{id}@EXAMPLE.TEST"
        };

    private static WorkLog CreateWorkLog(
        int employeeId,
        TimeOnly start,
        TimeOnly end) =>
        new()
        {
            EmployeeId = employeeId,
            Date = new DateOnly(2026, 1, 8),
            StartTime = start,
            EndTime = end
        };

    private static LeaveRequest CreateLeave(
        int employeeId,
        int leaveTypeId,
        DateOnly date,
        LeaveStatus status) =>
        new()
        {
            EmployeeId = employeeId,
            LeaveTypeId = leaveTypeId,
            StartDate = date,
            EndDate = date,
            WorkingDaysCount = 1,
            Status = status
        };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
