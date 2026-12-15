using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkillPledgeVFBJ1.Controllers;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;
using Xunit;
using Xunit.Sdk;

namespace SkillPledgeVFBJ1.Tests;

public class SqlServerWorkflowRegressionTests
{
    [Fact]
    public async Task Manager_export_returns_scoped_utf8_csv_from_sql_server()
    {
        var connectionString = GetTestConnectionString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllersWithViews();
            services.AddSingleton(TimeProvider.System);
            services.AddDbContext<ApplicationDbContext>(dbOptions =>
                dbOptions.UseSqlServer(connectionString));
            services.AddScoped<IEmployeeService, EmployeeService>();
            services.AddScoped<IPayrollCsvExportService, PayrollCsvExportService>();
            services.AddIdentityCore<IdentityUser>()
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.Database.EnsureCreatedAsync();

            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            Assert.True((await roleManager.CreateAsync(new IdentityRole("Manager"))).Succeeded);
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var managerUser = await CreateUserAsync(userManager, "payroll-manager");
            Assert.True((await userManager.AddToRoleAsync(managerUser, "Manager")).Succeeded);
            var employeeUser = await CreateUserAsync(userManager, "payroll-employee");
            var externalUser = await CreateUserAsync(userManager, "payroll-external");

            var department = new Department { Name = "Product, Research", Code = "PR" };
            var externalDepartment = new Department { Name = "Finance", Code = "FIN" };
            context.Departments.AddRange(department, externalDepartment);
            await context.SaveChangesAsync();

            var manager = CreateEmployee(managerUser.Id, "Morgan", "Manager", "10000000001", department.Id);
            var employee = CreateEmployee(employeeUser.Id, "Riley", "Worker", "10000000002", department.Id);
            var externalEmployee = CreateEmployee(
                externalUser.Id,
                "Casey",
                "External",
                "10000000003",
                externalDepartment.Id);
            context.Employees.AddRange(manager, employee, externalEmployee);
            await context.SaveChangesAsync();
            var reportDate = DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().DateTime);
            context.WorkLogs.Add(new WorkLog
            {
                EmployeeId = employee.Id,
                Date = reportDate,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(17, 0),
                BreakDurationMinutes = 60
            });
            await context.SaveChangesAsync();

            var controller = new EmployeesController(
                context,
                userManager,
                scope.ServiceProvider.GetRequiredService<IEmployeeService>(),
                scope.ServiceProvider.GetRequiredService<IPayrollCsvExportService>());
            var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, managerUser.Id),
                    new Claim(ClaimTypes.Role, "Manager")
                ], "payroll-integration-test"))
            };
            controller.ControllerContext = new ControllerContext(
                new ActionContext(httpContext, new RouteData(), new ControllerActionDescriptor()));

            var result = Assert.IsType<FileContentResult>(await controller.ExportPayrollCsv());
            var preamble = Encoding.UTF8.GetPreamble();
            Assert.Equal("text/csv", result.ContentType);
            Assert.Equal($"WorkPulse_Payroll_{reportDate:yyyy_MM}.csv", result.FileDownloadName);
            Assert.True(result.FileContents.AsSpan().StartsWith(preamble));

            var csv = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetString(result.FileContents, preamble.Length, result.FileContents.Length - preamble.Length);
            var rows = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(
                "OIB,FirstName,LastName,Department,Role,TotalWorkedHours,RegularHours,OvertimeHours,TotalVacationDays,RemainingVacationDays",
                rows[0]);
            Assert.Contains(
                $"{employee.OIB},Riley,Worker,\"Product, Research\",Employee,7,7,0,20,20",
                rows);
            Assert.DoesNotContain(externalEmployee.OIB, csv);
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Manager_can_approve_and_reject_pending_requests_in_own_department()
    {
        var connectionString = GetTestConnectionString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        string managerUserId;

        try
        {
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
            await using (var scope = provider.CreateAsyncScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await context.Database.EnsureCreatedAsync();
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                Assert.True((await roleManager.CreateAsync(new IdentityRole("Manager"))).Succeeded);
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
                var managerUser = await CreateUserAsync(userManager, "review-manager");
                managerUserId = managerUser.Id;
                Assert.True((await userManager.AddToRoleAsync(managerUser, "Manager")).Succeeded);
                var firstUser = await CreateUserAsync(userManager, "review-first");
                var secondUser = await CreateUserAsync(userManager, "review-second");

                var department = new Department { Name = "Review team", Code = "REV" };
                var leaveType = new LeaveType
                {
                    Name = "Personal leave",
                    DeductsFromVacation = false
                };
                context.Departments.Add(department);
                context.LeaveTypes.Add(leaveType);
                await context.SaveChangesAsync();
                var manager = CreateEmployee(
                    managerUser.Id,
                    "Manager",
                    "Reviewer",
                    "20000000001",
                    department.Id);
                var firstEmployee = CreateEmployee(
                    firstUser.Id,
                    "First",
                    "Employee",
                    "20000000002",
                    department.Id);
                var secondEmployee = CreateEmployee(
                    secondUser.Id,
                    "Second",
                    "Employee",
                    "20000000003",
                    department.Id);
                context.Employees.AddRange(manager, firstEmployee, secondEmployee);
                await context.SaveChangesAsync();

                var firstStart = GetNextWeekday(TimeProvider.System.GetLocalNow().DateTime, 14);
                var secondStart = GetNextWeekday(TimeProvider.System.GetLocalNow().DateTime, 35);
                var approveRequest = CreatePendingRequest(firstEmployee.Id, leaveType.Id, firstStart);
                var rejectRequest = CreatePendingRequest(secondEmployee.Id, leaveType.Id, secondStart);
                context.LeaveRequests.AddRange(approveRequest, rejectRequest);
                await context.SaveChangesAsync();

                var approved = await ReviewAsManagerAsync(
                    scope.ServiceProvider,
                    managerUser.Id,
                    approveRequest.Id,
                    rejectionReason: null);
                Assert.IsType<RedirectToActionResult>(approved);

                var rejected = await ReviewAsManagerAsync(
                    scope.ServiceProvider,
                    managerUser.Id,
                    rejectRequest.Id,
                    "Please choose different dates.");
                Assert.IsType<RedirectToActionResult>(rejected);
            }

            await using var verificationContext = new ApplicationDbContext(options);
            var reviewedRequests = await verificationContext.LeaveRequests
                .AsNoTracking()
                .OrderBy(request => request.Id)
                .ToListAsync();
            Assert.Equal(2, reviewedRequests.Count);
            Assert.Equal(LeaveStatus.Approved, reviewedRequests[0].Status);
            Assert.Equal(LeaveStatus.Rejected, reviewedRequests[1].Status);
            Assert.Equal(managerUserId, reviewedRequests[0].ReviewedByUserId);
            Assert.NotNull(reviewedRequests[0].ReviewedAt);
            Assert.Equal(managerUserId, reviewedRequests[1].ReviewedByUserId);
            Assert.NotNull(reviewedRequests[1].ReviewedAt);
            Assert.Equal("Please choose different dates.", reviewedRequests[1].RejectionReason);
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    private static string GetTestConnectionString()
    {
        if (!OperatingSystem.IsWindows() &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WORKPULSE_TEST_CONNECTION")))
        {
            throw SkipException.ForSkip(
                "The SQL Server workflow integration tests require LocalDB or WORKPULSE_TEST_CONNECTION.");
        }

        return new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("WORKPULSE_TEST_CONNECTION")
            ?? "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;MultipleActiveResultSets=true;Connect Timeout=30")
        {
            InitialCatalog = $"WorkPulseWorkflowTest_{Guid.NewGuid():N}"
        }.ConnectionString;
    }

    private static async Task<IdentityUser> CreateUserAsync(
        UserManager<IdentityUser> userManager,
        string prefix)
    {
        var userName = $"{prefix}@example.test";
        var user = new IdentityUser
        {
            UserName = userName,
            Email = userName,
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(user);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        return user;
    }

    private static Employee CreateEmployee(
        string userId,
        string firstName,
        string lastName,
        string oib,
        int departmentId) =>
        new()
        {
            UserId = userId,
            FirstName = firstName,
            LastName = lastName,
            OIB = oib,
            DepartmentId = departmentId,
            TotalVacationDays = 20
        };

    private static DateOnly GetNextWeekday(DateTime dateTime, int daysAhead)
    {
        var date = DateOnly.FromDateTime(dateTime).AddDays(daysAhead);
        while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            date = date.AddDays(1);
        }

        return date;
    }

    private static LeaveRequest CreatePendingRequest(
        int employeeId,
        int leaveTypeId,
        DateOnly startDate)
    {
        var endDate = startDate.AddDays(2);
        return new LeaveRequest
        {
            EmployeeId = employeeId,
            LeaveTypeId = leaveTypeId,
            StartDate = startDate,
            EndDate = endDate,
            WorkingDaysCount = LeaveRequest.CalculateWorkingDays(startDate, endDate),
            Status = LeaveStatus.Pending
        };
    }

    private static async Task<IActionResult> ReviewAsManagerAsync(
        IServiceProvider services,
        string managerUserId,
        int requestId,
        string? rejectionReason)
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, managerUserId),
                new Claim(ClaimTypes.Role, "Manager")
            ], "leave-review-integration-test"))
        };
        var controller = new LeaveRequestsController(
            context,
            userManager,
            services.GetRequiredService<ILeaveRequestService>())
        {
            ControllerContext = new ControllerContext(
                new ActionContext(httpContext, new RouteData(), new ControllerActionDescriptor())),
            TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
                httpContext,
                new TestTempDataProvider())
        };

        return rejectionReason is null
            ? await controller.Approve(requestId)
            : await controller.Reject(new LeaveReviewViewModel
            {
                Id = requestId,
                RejectionReason = rejectionReason
            });
    }

    private sealed class TestTempDataProvider : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(
            Microsoft.AspNetCore.Http.HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(
            Microsoft.AspNetCore.Http.HttpContext context,
            IDictionary<string, object> values)
        {
        }
    }
}
