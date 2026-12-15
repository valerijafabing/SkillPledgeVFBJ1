using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkillPledgeVFBJ1.Controllers;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;
using Xunit;
using Xunit.Sdk;

namespace SkillPledgeVFBJ1.Tests;

public class SqlServerWorkflowRegressionTests
{
    [Fact]
    public async Task Fresh_database_migrations_apply_and_create_employee_schema()
    {
        var connectionString = GetTestConnectionString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        try
        {
            await using var context = new ApplicationDbContext(options);
            await context.Database.MigrateAsync();

            Assert.True(await context.Database.CanConnectAsync());
            Assert.Empty(await context.Employees.ToListAsync());
            Assert.Equal(2, await context.Departments.CountAsync());
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Development_accounts_get_hashed_passwords_and_stable_demo_profiles_without_resetting_existing_users()
    {
        var connectionString = GetTestConnectionString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        const string managerPassword = "ManagerTestPass9!";
        const string employeePassword = "EmployeeTestPass9!";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DemoAccounts:ManagerPassword"] = managerPassword,
                ["DemoAccounts:EmployeePassword"] = employeePassword
            })
            .Build();

        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingleton(TimeProvider.System);
            services.AddDbContext<ApplicationDbContext>(dbOptions =>
                dbOptions.UseSqlServer(connectionString));
            services.AddScoped<IWorkLogService, WorkLogService>();
            services.AddScoped<IDashboardQueryService, DashboardQueryService>();
            services.AddScoped<IDashboardPreferenceService, DashboardPreferenceService>();
            services.AddDefaultIdentity<IdentityUser>(identityOptions =>
                identityOptions.SignIn.RequireConfirmedAccount = true)
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            using var provider = services.BuildServiceProvider();

            await using (var setupScope = provider.CreateAsyncScope())
            {
                var setupContext = setupScope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();
                await setupContext.Database.EnsureCreatedAsync();
                var setupUserManager = setupScope.ServiceProvider
                    .GetRequiredService<UserManager<IdentityUser>>();
                var unlinkedEmployeeAccount = new IdentityUser
                {
                    UserName = "employee@workpulse.local",
                    Email = "employee@workpulse.local",
                    EmailConfirmed = false
                };
                var createResult = await setupUserManager.CreateAsync(unlinkedEmployeeAccount);

                Assert.True(
                    createResult.Succeeded,
                    string.Join("; ", createResult.Errors.Select(error => error.Description)));
                Assert.False(await setupContext.Employees.AnyAsync());
            }

            await DbSeeder.SeedDevelopmentAccountsAsync(provider);
            using var scope = provider.CreateScope();
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<IdentityUser>>();
            var context = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var manager = await userManager.FindByEmailAsync("manager@workplus.local");
            var employee = await userManager.FindByEmailAsync("employee@workpulse.local");

            Assert.NotNull(manager);
            Assert.NotNull(employee);
            Assert.True(await userManager.CheckPasswordAsync(manager, managerPassword));
            Assert.True(await userManager.CheckPasswordAsync(employee, employeePassword));
            Assert.True(await userManager.IsInRoleAsync(manager, "Manager"));
            Assert.True(await userManager.IsInRoleAsync(employee, "Employee"));
            Assert.False(employee.EmailConfirmed);

            var managerDashboardController = new HomeController(
                context,
                userManager,
                scope.ServiceProvider.GetRequiredService<IDashboardQueryService>(),
                scope.ServiceProvider.GetRequiredService<IDashboardPreferenceService>());
            var managerHttpContext = CreateDashboardHttpContext(
                scope.ServiceProvider,
                manager,
                "Manager");
            managerDashboardController.ControllerContext = new ControllerContext(
                new ActionContext(
                    managerHttpContext,
                    new RouteData(),
                    new ControllerActionDescriptor()));
            managerDashboardController.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
                managerHttpContext,
                new TestTempDataProvider());

            var employeeDashboardController = new DashboardController(
                context,
                userManager,
                scope.ServiceProvider.GetRequiredService<IWorkLogService>(),
                scope.ServiceProvider.GetRequiredService<IDashboardQueryService>(),
                scope.ServiceProvider.GetRequiredService<IDashboardPreferenceService>(),
                TimeProvider.System,
                new SeasonalThemeAvailability(
                    Options.Create(new SeasonalThemeOptions()),
                    TimeProvider.System));
            var employeeHttpContext = CreateDashboardHttpContext(
                scope.ServiceProvider,
                employee,
                "Employee");
            employeeDashboardController.ControllerContext = new ControllerContext(
                new ActionContext(
                    employeeHttpContext,
                    new RouteData(),
                    new ControllerActionDescriptor()));
            employeeDashboardController.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
                employeeHttpContext,
                new TestTempDataProvider());

            Assert.IsType<ViewResult>(await managerDashboardController.Index());
            Assert.IsType<ViewResult>(await employeeDashboardController.Index());

            var profiles = await context.Employees
                .AsNoTracking()
                .Where(profile => profile.UserId == manager.Id || profile.UserId == employee.Id)
                .Include(profile => profile.Department)
                .ToListAsync();
            Assert.Equal(2, profiles.Count);
            Assert.All(profiles, profile => Assert.Equal("WorkPulse Demo", profile.Department.Name));
            Assert.All(profiles, profile => Assert.True(OibValidator.IsValidOib(profile.OIB)));
            var managerProfile = await context.Employees
                .SingleAsync(profile => profile.UserId == manager.Id);
            Assert.True(await context.Employees
                .AnyAsync(profile => profile.UserId == employee.Id));
            managerProfile.FirstName = "Retained";
            await context.SaveChangesAsync();

            configuration["DemoAccounts:ManagerPassword"] = "ChangedTestPass8!";
            await DbSeeder.SeedDevelopmentAccountsAsync(provider);

            Assert.True(await userManager.CheckPasswordAsync(manager, managerPassword));
            Assert.False(await userManager.CheckPasswordAsync(manager, "ChangedTestPass8!"));
            Assert.Equal(
                "Retained",
                await context.Employees
                    .Where(profile => profile.UserId == manager.Id)
                    .Select(profile => profile.FirstName)
                    .SingleAsync());
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Development_seeder_adds_Luka_and_keeps_manager_directory_in_sync()
    {
        var connectionString = GetTestConnectionString();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DemoAccounts:ManagerPassword"] = "ManagerTestPass9!",
                ["DemoAccounts:EmployeePassword"] = "EmployeeTestPass9!"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString));
        services.AddDefaultIdentity<IdentityUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        using var provider = services.BuildServiceProvider();

        try
        {
            int engineeringDepartmentId;
            string managerId;
            await using (var setupScope = provider.CreateAsyncScope())
            {
                var context = setupScope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();
                await context.Database.EnsureCreatedAsync();
                var engineering = new Department
                {
                    Name = "Software Engineering",
                    Code = "ENG"
                };
                var demo = new Department { Name = "WorkPulse Demo", Code = "DEMO" };
                context.Departments.AddRange(engineering, demo);
                await context.SaveChangesAsync();
                engineeringDepartmentId = engineering.Id;

                var userManager = setupScope.ServiceProvider
                    .GetRequiredService<UserManager<IdentityUser>>();
                var roleManager = setupScope.ServiceProvider
                    .GetRequiredService<RoleManager<IdentityRole>>();
                await roleManager.CreateAsync(new IdentityRole("Manager"));
                await roleManager.CreateAsync(new IdentityRole("Employee"));

                var manager = new IdentityUser
                {
                    UserName = "manager@workplus.local",
                    Email = "manager@workplus.local",
                    EmailConfirmed = true
                };
                Assert.True((await userManager.CreateAsync(manager)).Succeeded);
                Assert.True((await userManager.AddToRoleAsync(manager, "Manager")).Succeeded);
                managerId = manager.Id;

                context.Employees.Add(
                    CreateEmployee(manager.Id, "Demo", "Manager", "48392017460", demo.Id));
                await context.SaveChangesAsync();
            }

            await DbSeeder.SeedDevelopmentAccountsAsync(provider);
            await using (var moveLukaScope = provider.CreateAsyncScope())
            {
                var context = moveLukaScope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();
                var lukaProfile = await context.Employees
                    .SingleAsync(employee => employee.User.Email == "luka.babic@workpulse.test");
                Assert.Equal("Luka", lukaProfile.FirstName);
                lukaProfile.DepartmentId = engineeringDepartmentId;
                await context.SaveChangesAsync();
            }

            await DbSeeder.SeedDevelopmentAccountsAsync(provider);
            await DbSeeder.SeedDevelopmentAccountsAsync(provider);

            await using var verifyScope = provider.CreateAsyncScope();
            var verifyContext = verifyScope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var managerProfile = await verifyContext.Employees
                .AsNoTracking()
                .SingleAsync(employee => employee.UserId == managerId);
            Assert.Equal(engineeringDepartmentId, managerProfile.DepartmentId);
            Assert.Equal(
                "72613590826",
                await verifyContext.Employees
                    .Where(employee => employee.User.Email == "luka.babic@workpulse.test")
                    .Select(employee => employee.OIB)
                    .SingleAsync());
            Assert.Equal(
                1,
                await verifyContext.Employees.CountAsync(
                    employee => employee.User.Email == "luka.babic@workpulse.test"));

            var employeeService = new EmployeeService(
                verifyContext,
                verifyScope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(),
                verifyScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
                TimeProvider.System);
            var directory = await employeeService.GetDirectoryAsync(
                managerProfile.DepartmentId,
                search: null,
                sort: "name",
                page: 1);
            var lukaRows = directory.Items
                .Where(employee => employee.FirstName == "Luka" && employee.LastName == "Babić")
                .ToList();

            Assert.Single(lukaRows);
            Assert.Equal(3, directory.TotalCount);
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlServer(connectionString)
                    .Options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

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
                scope.ServiceProvider.GetRequiredService<IPayrollCsvExportService>(),
                scope.ServiceProvider.GetRequiredService<ILogger<EmployeesController>>());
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

            var result = Assert.IsType<FileStreamResult>(await controller.ExportPayrollCsv());
            var preamble = Encoding.UTF8.GetPreamble();
            Assert.Equal("text/csv; charset=utf-8", result.ContentType);
            Assert.Equal($"WorkPulse_Payroll_{reportDate:yyyy_MM}.csv", result.FileDownloadName);
            var fileContents = Assert.IsType<MemoryStream>(result.FileStream).ToArray();
            Assert.True(fileContents.AsSpan().StartsWith(preamble));

            var csv = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetString(fileContents, preamble.Length, fileContents.Length - preamble.Length);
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
        int firstEmployeeId;
        int secondEmployeeId;
        int departmentId;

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
                Assert.True(await userManager.IsInRoleAsync(managerUser, "Manager"));
                var managerPrincipal = await new UserClaimsPrincipalFactory<IdentityUser, IdentityRole>(
                    userManager,
                    roleManager,
                    Options.Create(new IdentityOptions()))
                    .CreateAsync(managerUser);
                Assert.True(managerPrincipal.IsInRole("Manager"));
                var firstUser = await CreateUserAsync(userManager, "review-first");
                var secondUser = await CreateUserAsync(userManager, "review-second");

                var department = new Department { Name = "Review team", Code = "REV" };
                var leaveType = new LeaveType
                {
                    Name = "Annual leave",
                    DeductsFromVacation = true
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
                firstEmployeeId = firstEmployee.Id;
                secondEmployeeId = secondEmployee.Id;
                departmentId = department.Id;

                var firstStart = GetPreviousWeekday(TimeProvider.System.GetLocalNow().DateTime, 14);
                var secondStart = GetNextWeekday(TimeProvider.System.GetLocalNow().DateTime, 35);
                Assert.True(firstStart < DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().DateTime));
                var approveRequest = CreatePendingRequest(firstEmployee.Id, leaveType.Id, firstStart);
                var rejectRequest = CreatePendingRequest(secondEmployee.Id, leaveType.Id, secondStart);
                var overlapRequest = CreatePendingRequest(secondEmployee.Id, leaveType.Id, firstStart);
                context.LeaveRequests.AddRange(approveRequest, rejectRequest, overlapRequest);
                await context.SaveChangesAsync();

                var listController = new LeaveRequestsController(
                    context,
                    scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(),
                    scope.ServiceProvider.GetRequiredService<ILeaveRequestService>())
                {
                    ControllerContext = new ControllerContext(new ActionContext(
                        new Microsoft.AspNetCore.Http.DefaultHttpContext
                        {
                            RequestServices = scope.ServiceProvider,
                            User = managerPrincipal
                        },
                        new RouteData(),
                        new ControllerActionDescriptor()))
                };
                var listResult = Assert.IsType<ViewResult>(await listController.Index());
                var leaveList = Assert.IsType<LeaveRequestListViewModel>(listResult.Model);
                Assert.Equal(3, leaveList.Requests.Count);
                Assert.All(leaveList.Requests, request => Assert.Equal(LeaveStatus.Pending, request.Status));

                var blockedController = CreateManagerLeaveController(
                    scope.ServiceProvider,
                    managerUser.Id);
                Assert.IsType<RedirectToActionResult>(
                    await blockedController.Approve(approveRequest.Id));
                Assert.Equal(
                    "Department conflict: another employee has overlapping pending or approved leave.",
                    blockedController.TempData["ErrorMessage"]);
                Assert.Equal(LeaveStatus.Pending, approveRequest.Status);
                context.LeaveRequests.Remove(overlapRequest);
                await context.SaveChangesAsync();

                var approveController = CreateManagerLeaveController(
                    scope.ServiceProvider,
                    managerUser.Id);
                var approved = await approveController.Approve(approveRequest.Id);
                Assert.IsType<RedirectToActionResult>(approved);
                Assert.Equal("Leave request approved.", approveController.TempData["StatusMessage"]);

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

            var approvedEmployee = await verificationContext.Employees
                .Include(employee => employee.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
                .SingleAsync(employee => employee.Id == firstEmployeeId);
            var deniedEmployee = await verificationContext.Employees
                .Include(employee => employee.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
                .SingleAsync(employee => employee.Id == secondEmployeeId);
            Assert.Equal(
                reviewedRequests[0].WorkingDaysCount,
                approvedEmployee.CalculateUsedVacationDays(reviewedRequests[0].StartDate.Year));
            Assert.Equal(
                0,
                deniedEmployee.CalculateUsedVacationDays(reviewedRequests[1].StartDate.Year));

            var employeeService = new LeaveRequestService(
                verificationContext,
                TimeProvider.System,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<LeaveRequestService>.Instance);
            var employeeList = await employeeService.GetRequestsAsync(
                firstEmployeeId,
                departmentId,
                isManager: false,
                page: 1);
            Assert.Contains(
                employeeList.Requests,
                request => request.Status == LeaveStatus.Approved &&
                    request.ReviewedByUserId == managerUserId);
            var deniedEmployeeList = await employeeService.GetRequestsAsync(
                secondEmployeeId,
                departmentId,
                isManager: false,
                page: 1);
            Assert.Contains(
                deniedEmployeeList.Requests,
                request => request.Status == LeaveStatus.Rejected &&
                    request.RejectionReason == "Please choose different dates.");
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    private static Microsoft.AspNetCore.Http.DefaultHttpContext CreateDashboardHttpContext(
        IServiceProvider services,
        IdentityUser user,
        string role)
    {
        return new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName ?? user.Id),
                new Claim(ClaimTypes.Role, role)
            ], "development-account-dashboard-test"))
        };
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

    private static DateOnly GetPreviousWeekday(DateTime dateTime, int daysBehind)
    {
        var date = DateOnly.FromDateTime(dateTime).AddDays(-daysBehind);
        while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            date = date.AddDays(-1);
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
        var controller = CreateManagerLeaveController(services, managerUserId);
        return rejectionReason is null
            ? await controller.Approve(requestId)
            : await controller.Deny(new LeaveReviewViewModel
            {
                Id = requestId,
                RejectionReason = rejectionReason
            });
    }

    private static LeaveRequestsController CreateManagerLeaveController(
        IServiceProvider services,
        string managerUserId)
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
        return controller;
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
