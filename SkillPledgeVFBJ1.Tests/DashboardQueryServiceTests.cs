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
        Assert.False(managerHome.HasMonthlyOvertimeTrend);
        Assert.Empty(managerHome.MonthlyOvertimeTrendLabels);
        Assert.Empty(managerHome.MonthlyOvertimeTrendHours);
    }

    [Fact]
    public async Task Manager_dashboard_uses_department_scoped_history_and_timestamped_activity()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"ManagerDashboardHistory_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var department = new Department { Id = 1, Name = "Engineering", Code = "ENG" };
        var otherDepartment = new Department { Id = 2, Name = "Design", Code = "DSN" };
        var manager = CreateEmployee("employee-1", "Mina", "Manager", department.Id);
        var outsideEmployee = CreateEmployee("employee-2", "Private", "Employee", otherDepartment.Id);
        context.Departments.AddRange(department, otherDepartment);
        context.Users.AddRange(CreateUser("employee-1"), CreateUser("employee-2"));
        context.Employees.AddRange(manager, outsideEmployee);
        var leaveType = new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        };
        context.LeaveTypes.Add(leaveType);

        var workLogs = new[]
        {
            CreateWorkLog(manager.Id, new DateOnly(2026, 1, 12), new TimeOnly(8, 0), new TimeOnly(17, 0)),
            CreateWorkLog(manager.Id, new DateOnly(2026, 2, 12), new TimeOnly(8, 0), new TimeOnly(17, 0)),
            CreateWorkLog(manager.Id, new DateOnly(2026, 3, 12), new TimeOnly(8, 0), new TimeOnly(17, 0)),
            CreateWorkLog(outsideEmployee.Id, new DateOnly(2026, 1, 12), new TimeOnly(8, 0), new TimeOnly(20, 0))
        };
        foreach (var workLog in workLogs)
        {
            workLog.CreatedAt = workLog.Date.ToDateTime(
                new TimeOnly(18, 0),
                DateTimeKind.Utc);
        }
        context.WorkLogs.AddRange(workLogs);

        var approvedRequest = CreateLeave(
            manager.Id,
            leaveType.Id,
            new DateOnly(2026, 3, 23),
            LeaveStatus.Approved);
        approvedRequest.CreatedAt = new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc);
        approvedRequest.ReviewedAt = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc);
        var rejectedRequest = CreateLeave(
            manager.Id,
            leaveType.Id,
            new DateOnly(2026, 3, 24),
            LeaveStatus.Rejected);
        rejectedRequest.CreatedAt = new DateTime(2026, 3, 3, 10, 0, 0, DateTimeKind.Utc);
        rejectedRequest.ReviewedAt = new DateTime(2026, 3, 4, 10, 0, 0, DateTimeKind.Utc);
        var outsideRequest = CreateLeave(
            outsideEmployee.Id,
            leaveType.Id,
            new DateOnly(2026, 3, 25),
            LeaveStatus.Approved);
        outsideRequest.CreatedAt = new DateTime(2026, 3, 5, 10, 0, 0, DateTimeKind.Utc);
        outsideRequest.ReviewedAt = new DateTime(2026, 3, 6, 10, 0, 0, DateTimeKind.Utc);
        context.LeaveRequests.AddRange(approvedRequest, rejectedRequest, outsideRequest);
        await context.SaveChangesAsync();

        var service = new DashboardQueryService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 4, 15, 12, 0, 0, TimeSpan.Zero)));
        var model = await service.GetManagerHomeAsync(manager.Id, department.Id);

        Assert.NotNull(model);
        Assert.True(model.HasMonthlyOvertimeTrend);
        Assert.Equal(new[] { "Jan 26", "Feb 26", "Mar 26" }, model.MonthlyOvertimeTrendLabels);
        Assert.Equal(new[] { 1d, 1d, 1d }, model.MonthlyOvertimeTrendHours);
        Assert.Equal(0, model.MonthlyOvertimeHours);
        Assert.Contains(model.RecentActivity, activity => activity.Title == "Leave request approved");
        Assert.Contains(model.RecentActivity, activity => activity.Title == "Leave request rejected");
        Assert.Contains(model.RecentActivity, activity => activity.Title == "Work hours recorded");
        Assert.DoesNotContain(model.RecentActivity, activity => activity.EmployeeName.Contains("Private"));
    }

    [Fact]
    public async Task Employee_dashboard_uses_period_scoped_hours_and_only_compares_complete_previous_weeks()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"DashboardPeriods_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var department = new Department { Id = 1, Name = "Engineering", Code = "ENG" };
        var employee = CreateEmployee("employee-1", "Test", "Employee", department.Id);
        var otherEmployee = CreateEmployee("employee-2", "Other", "Employee", department.Id);
        context.Departments.Add(department);
        context.Users.AddRange(CreateUser("employee-1"), CreateUser("employee-2"));
        context.Employees.AddRange(employee, otherEmployee);

        var previousWeekdays = Enumerable.Range(9, 5)
            .Select(day => new DateOnly(2026, 3, day))
            .ToList();
        context.WorkLogs.AddRange(previousWeekdays.Select(date =>
            CreateWorkLog(employee.Id, date, new TimeOnly(8, 0), new TimeOnly(16, 0))));
        context.WorkLogs.AddRange(
            CreateWorkLog(employee.Id, new DateOnly(2026, 3, 16), new TimeOnly(8, 0), new TimeOnly(13, 0)),
            CreateWorkLog(employee.Id, new DateOnly(2026, 3, 17), new TimeOnly(8, 0), new TimeOnly(16, 0)),
            CreateWorkLog(employee.Id, new DateOnly(2025, 12, 31), new TimeOnly(8, 0), new TimeOnly(18, 0)),
            CreateWorkLog(otherEmployee.Id, new DateOnly(2026, 3, 16), new TimeOnly(8, 0), new TimeOnly(18, 0)));
        var leaveType = new LeaveType { Id = 1, Name = "Annual leave", DeductsFromVacation = true };
        context.LeaveTypes.Add(leaveType);
        var pendingLeave = CreateLeave(
            employee.Id,
            leaveType.Id,
            new DateOnly(2026, 3, 18),
            LeaveStatus.Pending);
        pendingLeave.EndDate = new DateOnly(2026, 3, 19);
        pendingLeave.WorkingDaysCount = 2;
        context.LeaveRequests.AddRange(
            CreateLeave(employee.Id, leaveType.Id, new DateOnly(2026, 3, 25), LeaveStatus.Approved),
            pendingLeave);
        await context.SaveChangesAsync();

        var service = new DashboardQueryService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 3, 16, 12, 0, 0, TimeSpan.Zero)));
        var model = await service.GetEmployeeDashboardAsync(employee.Id);

        Assert.NotNull(model);
        Assert.True(model.HasPreviousWeekComparison);
        Assert.Equal(40, model.PreviousWeekWorkedHours);
        Assert.Equal(5, model.WeeklyWorkedHours);
        Assert.Equal(-35, model.WeeklyHoursDifference);
        Assert.Equal(45, model.MonthlyWorkedHours);
        Assert.Equal(6, model.MonthlyWorkdaysCount);
        Assert.Equal(45, model.YearToDateWorkedHours);
        Assert.Equal(0, model.YearToDateOvertimeHours);
        Assert.Equal(6, model.YearToDateWorkLogCount);
        Assert.Equal(1, model.LeaveBalance.UsedDays);
        Assert.Equal(19, model.LeaveBalance.RemainingDays);
        Assert.Equal(2, model.PendingLeaveDays);
        var upcomingLeave = Assert.Single(model.UpcomingApprovedLeave);
        Assert.Equal(9, upcomingLeave.DaysUntilStart);
        Assert.False(upcomingLeave.IsCurrentlyActive);
        Assert.DoesNotContain(model.WorkLogs, workLog => workLog.Date == new DateOnly(2025, 12, 31));
        Assert.DoesNotContain(model.WorkLogs, workLog => workLog.Date == new DateOnly(2026, 3, 17));
        Assert.DoesNotContain(model.RecentWorkLogs, workLog => workLog.Date == new DateOnly(2026, 3, 17));
    }

    [Fact]
    public async Task Employee_dashboard_hides_previous_week_comparison_when_a_weekday_is_unrecorded()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"DashboardIncompleteWeek_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var department = new Department { Id = 1, Name = "Engineering", Code = "ENG" };
        var employee = CreateEmployee("employee-1", "Test", "Employee", department.Id);
        context.Departments.Add(department);
        context.Users.Add(CreateUser("employee-1"));
        context.Employees.Add(employee);
        context.WorkLogs.AddRange(Enumerable.Range(9, 4).Select(day =>
            CreateWorkLog(
                employee.Id,
                new DateOnly(2026, 3, day),
                new TimeOnly(8, 0),
                new TimeOnly(16, 0))));
        await context.SaveChangesAsync();

        var service = new DashboardQueryService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 3, 16, 12, 0, 0, TimeSpan.Zero)));
        var model = await service.GetEmployeeDashboardAsync(employee.Id);

        Assert.NotNull(model);
        Assert.False(model.HasPreviousWeekComparison);
    }

    [Fact]
    public async Task Employee_year_summary_uses_only_selected_year_and_employee_records()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"EmployeeYearSummary_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var department = new Department { Id = 1, Name = "Engineering", Code = "ENG" };
        var employee = CreateEmployee("employee-1", "Test", "Employee", department.Id);
        var otherEmployee = CreateEmployee("employee-2", "Other", "Employee", department.Id);
        context.Departments.Add(department);
        context.Users.AddRange(CreateUser("employee-1"), CreateUser("employee-2"));
        context.Employees.AddRange(employee, otherEmployee);
        var annualLeave = new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        };
        var unpaidLeave = new LeaveType
        {
            Id = 2,
            Name = "Unpaid leave",
            DeductsFromVacation = false
        };
        context.LeaveTypes.AddRange(annualLeave, unpaidLeave);
        context.WorkLogs.AddRange(
            new WorkLog
            {
                EmployeeId = employee.Id,
                Date = new DateOnly(2025, 3, 3),
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(12, 0)
            },
            new WorkLog
            {
                EmployeeId = employee.Id,
                Date = new DateOnly(2025, 3, 3),
                StartTime = new TimeOnly(13, 0),
                EndTime = new TimeOnly(18, 0)
            },
            new WorkLog
            {
                EmployeeId = employee.Id,
                Date = new DateOnly(2025, 3, 4),
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(14, 0)
            },
            CreateWorkLog(employee.Id, new DateOnly(2026, 1, 5), new TimeOnly(8, 0), new TimeOnly(18, 0)),
            CreateWorkLog(otherEmployee.Id, new DateOnly(2025, 3, 3), new TimeOnly(8, 0), new TimeOnly(18, 0)));
        context.LeaveRequests.AddRange(
            new LeaveRequest
            {
                EmployeeId = employee.Id,
                LeaveTypeId = annualLeave.Id,
                StartDate = new DateOnly(2024, 12, 31),
                EndDate = new DateOnly(2025, 1, 2),
                WorkingDaysCount = 3,
                Status = LeaveStatus.Approved
            },
            new LeaveRequest
            {
                EmployeeId = employee.Id,
                LeaveTypeId = unpaidLeave.Id,
                StartDate = new DateOnly(2025, 6, 2),
                EndDate = new DateOnly(2025, 6, 2),
                WorkingDaysCount = 1,
                Status = LeaveStatus.Approved
            },
            new LeaveRequest
            {
                EmployeeId = otherEmployee.Id,
                LeaveTypeId = annualLeave.Id,
                StartDate = new DateOnly(2025, 4, 7),
                EndDate = new DateOnly(2025, 4, 7),
                WorkingDaysCount = 1,
                Status = LeaveStatus.Approved
            });
        await context.SaveChangesAsync();

        var service = new DashboardQueryService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 8, 12, 0, 0, TimeSpan.Zero)));
        var model = await service.GetEmployeeYearSummaryAsync(employee.Id, 2025);

        Assert.NotNull(model);
        Assert.Equal(2025, model.Year);
        Assert.Equal(15, model.TotalWorkingHours);
        Assert.Equal(1, model.OvertimeHours);
        Assert.Equal(2, model.AnnualLeaveDaysUsed);
        Assert.Equal(3, model.WorkLogCount);
        Assert.Equal(2, model.ApprovedLeaveRequestCount);
        Assert.Equal(7.5, model.AverageHoursPerRecordedWorkday);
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
        CreateWorkLog(employeeId, new DateOnly(2026, 1, 8), start, end);

    private static WorkLog CreateWorkLog(
        int employeeId,
        DateOnly date,
        TimeOnly start,
        TimeOnly end) =>
        new()
        {
            EmployeeId = employeeId,
            Date = date,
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
