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

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
