using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SkillPledgeVFBJ1.Controllers;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using Xunit;
using Xunit.Sdk;

namespace SkillPledgeVFBJ1.Tests;

public class LeaveApprovalConcurrencyTests
{
    [Fact]
    public async Task Concurrent_approvals_cannot_approve_conflicting_department_leave()
    {
        if (!OperatingSystem.IsWindows() &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WORKPULSE_TEST_CONNECTION")))
        {
            throw SkipException.ForSkip(
                "The SQL Server concurrency integration test requires LocalDB or WORKPULSE_TEST_CONNECTION.");
        }

        var connectionString = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("WORKPULSE_TEST_CONNECTION")
            ?? "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;MultipleActiveResultSets=true;Connect Timeout=30")
        {
            InitialCatalog = $"WorkPulseApprovalTest_{Guid.NewGuid():N}"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        try
        {
            var (managerId, requestIds) = await SeedDatabaseAsync(options);
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllersWithViews();
            services.AddSingleton(TimeProvider.System);
            services.AddDbContext<ApplicationDbContext>(dbOptions =>
                dbOptions.UseSqlServer(connectionString));
            services.AddScoped<ILeaveRequestService, LeaveRequestService>();
            services.AddIdentityCore<IdentityUser>()
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            using var provider = services.BuildServiceProvider();

            var approvalResults = await Task.WhenAll(requestIds.Select(requestId =>
                ApproveAsManagerAsync(provider, managerId, requestId)));

            Assert.All(approvalResults, result => Assert.IsType<RedirectToActionResult>(result));

            await using var verificationContext = new ApplicationDbContext(options);
            var statuses = await verificationContext.LeaveRequests
                .Where(request => requestIds.Contains(request.Id))
                .Select(request => request.Status)
                .ToListAsync();
            Assert.Equal(2, statuses.Count);
            Assert.All(statuses, status => Assert.Equal(LeaveStatus.Pending, status));
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<(string ManagerId, int[] RequestIds)> SeedDatabaseAsync(
        DbContextOptions<ApplicationDbContext> options)
    {
        await using var context = new ApplicationDbContext(options);
        await context.Database.EnsureCreatedAsync();

        var manager = new IdentityUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "manager@example.test",
            NormalizedUserName = "MANAGER@EXAMPLE.TEST",
            Email = "manager@example.test",
            NormalizedEmail = "MANAGER@EXAMPLE.TEST"
        };
        var firstUser = CreateIdentityUser("first");
        var secondUser = CreateIdentityUser("second");
        var department = new Department { Name = "Concurrency test", Code = "CT" };
        var leaveType = new LeaveType
        {
            Name = "Annual leave",
            DeductsFromVacation = true
        };
        context.Users.AddRange(manager, firstUser, secondUser);
        context.Departments.Add(department);
        context.LeaveTypes.Add(leaveType);
        await context.SaveChangesAsync();

        var firstEmployee = new Employee
        {
            UserId = firstUser.Id,
            FirstName = "First",
            LastName = "Employee",
            OIB = "10000000001",
            DepartmentId = department.Id
        };
        var managerEmployee = new Employee
        {
            UserId = manager.Id,
            FirstName = "Manager",
            LastName = "User",
            OIB = "30000000003",
            DepartmentId = department.Id
        };
        var secondEmployee = new Employee
        {
            UserId = secondUser.Id,
            FirstName = "Second",
            LastName = "Employee",
            OIB = "10000000002",
            DepartmentId = department.Id
        };
        context.Employees.AddRange(managerEmployee, firstEmployee, secondEmployee);
        await context.SaveChangesAsync();

        var start = DateOnly.FromDateTime(DateTime.Today).AddDays(14);
        var end = start.AddDays(4);
        var requests = new[]
        {
            CreatePendingRequest(firstEmployee.Id, leaveType.Id, start, end),
            CreatePendingRequest(secondEmployee.Id, leaveType.Id, start, end)
        };
        context.LeaveRequests.AddRange(requests);
        await context.SaveChangesAsync();

        return (manager.Id, requests.Select(request => request.Id).ToArray());
    }

    private static async Task<IActionResult> ApproveAsManagerAsync(
        IServiceProvider services,
        string managerId,
        int requestId)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, managerId),
                new Claim(ClaimTypes.Role, "Manager")
            ], "integration-test"))
        };
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ControllerActionDescriptor
            {
                ControllerName = "LeaveRequests",
                ActionName = "Approve"
            });
        var controller = new LeaveRequestsController(
            context,
            userManager,
            scope.ServiceProvider.GetRequiredService<ILeaveRequestService>())
        {
            ControllerContext = new ControllerContext(actionContext),
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };

        return await controller.Approve(requestId);
    }

    private static IdentityUser CreateIdentityUser(string prefix)
    {
        var userName = $"{prefix}@example.test";
        return new IdentityUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = userName,
            NormalizedEmail = userName.ToUpperInvariant()
        };
    }

    private static LeaveRequest CreatePendingRequest(
        int employeeId,
        int leaveTypeId,
        DateOnly start,
        DateOnly end)
    {
        return new LeaveRequest
        {
            EmployeeId = employeeId,
            LeaveTypeId = leaveTypeId,
            StartDate = start,
            EndDate = end,
            WorkingDaysCount = LeaveRequest.CalculateWorkingDays(start, end),
            Status = LeaveStatus.Pending
        };
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) =>
            new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }
}
