using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class LeaveRequestServiceTests
{
    [Fact]
    public async Task Leave_request_cannot_be_created_for_weekend_only_dates()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"LeaveRequestServiceTests_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        context.LeaveTypes.Add(new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        });
        await context.SaveChangesAsync();

        var service = new LeaveRequestService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            NullLogger<LeaveRequestService>.Instance);
        var result = await service.CreateAsync(
            employeeId: 1,
            leaveTypeId: 1,
            startDate: new DateOnly(2026, 1, 3),
            endDate: new DateOnly(2026, 1, 4),
            reason: null,
            requesterUserId: "test-user");

        Assert.Equal(LeaveRequestOperationStatus.NoWorkingDays, result.Status);
        Assert.Empty(await context.LeaveRequests.ToListAsync());
    }

    [Fact]
    public async Task Reversed_leave_dates_are_rejected_before_database_changes()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"LeaveRequestServiceTests_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var service = new LeaveRequestService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            NullLogger<LeaveRequestService>.Instance);

        var result = await service.CreateAsync(
            employeeId: 1,
            leaveTypeId: 1,
            startDate: new DateOnly(2026, 1, 5),
            endDate: new DateOnly(2026, 1, 4),
            reason: null,
            requesterUserId: "test-user");

        Assert.Equal(LeaveRequestOperationStatus.InvalidDateRange, result.Status);
        Assert.Empty(await context.LeaveRequests.ToListAsync());
    }

    [Fact]
    public async Task Leave_request_list_uses_database_pagination()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"LeaveRequestServiceTests_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        context.Departments.Add(new Department
        {
            Id = 1,
            Name = "Engineering",
            Code = "ENG"
        });
        context.Users.Add(new IdentityUser
        {
            Id = "employee",
            UserName = "employee@example.test",
            NormalizedUserName = "EMPLOYEE@EXAMPLE.TEST"
        });
        context.Employees.Add(new Employee
        {
            Id = 1,
            UserId = "employee",
            FirstName = "Test",
            LastName = "Employee",
            OIB = "12345678901",
            DepartmentId = 1
        });
        context.LeaveTypes.Add(new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        });
        context.LeaveRequests.AddRange(Enumerable.Range(1, 21).Select(index =>
            new LeaveRequest
            {
                Id = index,
                EmployeeId = 1,
                LeaveTypeId = 1,
                StartDate = new DateOnly(2027, 1, 4),
                EndDate = new DateOnly(2027, 1, 4),
                WorkingDaysCount = 1,
                CreatedAt = new DateTime(2026, 1, 1).AddMinutes(index),
                Status = LeaveStatus.Pending
            }));
        await context.SaveChangesAsync();

        var service = new LeaveRequestService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            NullLogger<LeaveRequestService>.Instance);
        var firstPage = await service.GetRequestsAsync(1, 1, isManager: false, page: 1);
        var secondPage = await service.GetRequestsAsync(1, 1, isManager: false, page: 2);

        Assert.Equal(21, firstPage.TotalCount);
        Assert.Equal(20, firstPage.Requests.Count);
        Assert.Single(secondPage.Requests);
        Assert.Empty(firstPage.Requests.Select(request => request.Id)
            .Intersect(secondPage.Requests.Select(request => request.Id)));
    }

    [Fact]
    public async Task Manager_request_list_prioritizes_pending_department_requests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"ManagerLeaveList_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        context.Departments.AddRange(
            new Department { Id = 1, Name = "Engineering", Code = "ENG" },
            new Department { Id = 2, Name = "Design", Code = "DSN" });
        context.Employees.AddRange(
            new Employee
            {
                Id = 1,
                UserId = "manager",
                FirstName = "Manager",
                LastName = "Reviewer",
                OIB = "11111111111",
                DepartmentId = 1
            },
            new Employee
            {
                Id = 2,
                UserId = "employee",
                FirstName = "Team",
                LastName = "Employee",
                OIB = "22222222222",
                DepartmentId = 1
            },
            new Employee
            {
                Id = 3,
                UserId = "external",
                FirstName = "Outside",
                LastName = "Employee",
                OIB = "33333333333",
                DepartmentId = 2
            });
        context.LeaveTypes.Add(new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        });
        context.LeaveRequests.AddRange(
            Enumerable.Range(1, 21).Select(index => new LeaveRequest
            {
                Id = index,
                EmployeeId = 2,
                LeaveTypeId = 1,
                StartDate = new DateOnly(2027, 1, 4),
                EndDate = new DateOnly(2027, 1, 4),
                WorkingDaysCount = 1,
                CreatedAt = new DateTime(2026, 1, 2).AddMinutes(index),
                Status = LeaveStatus.Approved
            }));
        context.LeaveRequests.AddRange(
            new LeaveRequest
            {
                Id = 22,
                EmployeeId = 2,
                LeaveTypeId = 1,
                StartDate = new DateOnly(2027, 1, 5),
                EndDate = new DateOnly(2027, 1, 5),
                WorkingDaysCount = 1,
                CreatedAt = new DateTime(2026, 1, 1),
                Status = LeaveStatus.Pending
            },
            new LeaveRequest
            {
                Id = 23,
                EmployeeId = 3,
                LeaveTypeId = 1,
                StartDate = new DateOnly(2027, 1, 5),
                EndDate = new DateOnly(2027, 1, 5),
                WorkingDaysCount = 1,
                CreatedAt = new DateTime(2026, 1, 1),
                Status = LeaveStatus.Pending
            });
        await context.SaveChangesAsync();

        var service = new LeaveRequestService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            NullLogger<LeaveRequestService>.Instance);
        var managerList = await service.GetRequestsAsync(1, 1, isManager: true, page: 1);

        Assert.Equal(22, managerList.TotalCount);
        Assert.Equal(20, managerList.Requests.Count);
        Assert.Equal(LeaveStatus.Pending, managerList.Requests[0].Status);
        Assert.Equal(22, managerList.Requests[0].Id);
        Assert.DoesNotContain(managerList.Requests, request => request.Id == 23);
    }

    [Fact]
    public async Task Leave_preview_reports_days_balances_and_department_conflicts_using_server_rules()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"LeavePlannerPreview_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        context.Departments.Add(new Department
        {
            Id = 1,
            Name = "Engineering",
            Code = "ENG"
        });
        context.Employees.AddRange(
            new Employee
            {
                Id = 1,
                UserId = "employee",
                FirstName = "Test",
                LastName = "Employee",
                OIB = "12345678901",
                DepartmentId = 1,
                TotalVacationDays = 20
            },
            new Employee
            {
                Id = 2,
                UserId = "colleague",
                FirstName = "Other",
                LastName = "Employee",
                OIB = "22345678901",
                DepartmentId = 1
            });
        var annualLeave = new LeaveType
        {
            Id = 1,
            Name = "Annual leave",
            DeductsFromVacation = true
        };
        context.LeaveTypes.Add(annualLeave);
        context.LeaveRequests.AddRange(
            new LeaveRequest
            {
                EmployeeId = 1,
                LeaveTypeId = 1,
                StartDate = new DateOnly(2026, 2, 2),
                EndDate = new DateOnly(2026, 2, 2),
                WorkingDaysCount = 1,
                Status = LeaveStatus.Approved
            },
            new LeaveRequest
            {
                EmployeeId = 2,
                LeaveTypeId = 1,
                StartDate = new DateOnly(2026, 3, 9),
                EndDate = new DateOnly(2026, 3, 13),
                WorkingDaysCount = 5,
                Status = LeaveStatus.Pending
            });
        await context.SaveChangesAsync();
        var service = new LeaveRequestService(
            context,
            new FixedTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            NullLogger<LeaveRequestService>.Instance);

        var validPreview = await service.PreviewAsync(
            1,
            1,
            new DateOnly(2026, 2, 9),
            new DateOnly(2026, 2, 11));
        var departmentConflict = await service.PreviewAsync(
            1,
            1,
            new DateOnly(2026, 3, 9),
            new DateOnly(2026, 3, 13));
        var insufficientBalance = await service.PreviewAsync(
            1,
            1,
            new DateOnly(2026, 4, 6),
            new DateOnly(2026, 5, 1));
        var weekendOnly = await service.PreviewAsync(
            1,
            1,
            new DateOnly(2026, 4, 4),
            new DateOnly(2026, 4, 5));

        Assert.True(validPreview.IsValid);
        Assert.Equal(3, validPreview.WorkingDays);
        Assert.Equal(19, validPreview.CurrentAnnualLeaveBalance);
        Assert.Equal(16, validPreview.EstimatedRemainingBalance);
        Assert.True(departmentConflict.HasDepartmentConflict);
        Assert.Contains(departmentConflict.ValidationMessages, message => message.Contains("department"));
        Assert.Contains(insufficientBalance.ValidationMessages, message => message.Contains("Insufficient"));
        Assert.Equal(0, weekendOnly.WorkingDays);
        Assert.False(weekendOnly.IsValid);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
