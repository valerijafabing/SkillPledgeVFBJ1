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
    public async Task Development_accounts_create_missing_users_and_preserve_existing_users()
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
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddUserValidator<AllowedAccountEmailUserValidator>();
            services.AddScoped<IUserConfirmation<IdentityUser>, AllowlistedAccountConfirmation>();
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
            var manager = await userManager.FindByEmailAsync("manager@workpulse.local");
            var employee = await userManager.FindByEmailAsync("employee@workpulse.local");

            Assert.NotNull(manager);
            Assert.NotNull(employee);
            Assert.True(await userManager.CheckPasswordAsync(manager, managerPassword));
            Assert.False(await userManager.HasPasswordAsync(employee));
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
            Assert.Equal(
                ("Janja", "Katic"),
                (profiles.Single(profile => profile.UserId == manager.Id).FirstName,
                    profiles.Single(profile => profile.UserId == manager.Id).LastName));
            Assert.Equal(
                ("Eugen", "Kovac"),
                (profiles.Single(profile => profile.UserId == employee.Id).FirstName,
                    profiles.Single(profile => profile.UserId == employee.Id).LastName));
            var managerProfile = await context.Employees
                .SingleAsync(profile => profile.UserId == manager.Id);
            Assert.True(await context.Employees
                .AnyAsync(profile => profile.UserId == employee.Id));
            managerProfile.FirstName = "Retained";
            await context.SaveChangesAsync();

            configuration["DemoAccounts:ManagerPassword"] = "ChangedTestPass8!";
            await DbSeeder.SeedDevelopmentAccountsAsync(provider);
            await context.Entry(manager).ReloadAsync();
            await context.Entry(managerProfile).ReloadAsync();

            Assert.True(await userManager.CheckPasswordAsync(manager, managerPassword));
            Assert.False(await userManager.CheckPasswordAsync(manager, "ChangedTestPass8!"));
            Assert.Equal(
                "Janja",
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
    public async Task Startup_seeding_creates_missing_accounts_and_repairs_roles_without_overwriting_existing_users()
    {
        var connectionString = GetTestConnectionString();
        const string existingPassword = "ExistingManagerPass9!";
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
            services.AddDbContext<ApplicationDbContext>(dbOptions =>
                dbOptions.UseSqlServer(connectionString));
            services.AddDefaultIdentity<IdentityUser>()
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddUserValidator<AllowedAccountEmailUserValidator>();
            using var provider = services.BuildServiceProvider();

            IdentityUser existingManager;
            using (var setupScope = provider.CreateScope())
            {
                var context = setupScope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();
                await context.Database.EnsureCreatedAsync();
                var userManager = setupScope.ServiceProvider
                    .GetRequiredService<UserManager<IdentityUser>>();
                existingManager = new IdentityUser
                {
                    UserName = "existing-manager",
                    Email = DemoAccountEmailPolicy.ManagerEmail,
                    EmailConfirmed = false
                };
                var createResult = await userManager.CreateAsync(existingManager, existingPassword);
                Assert.True(
                    createResult.Succeeded,
                    string.Join("; ", createResult.Errors.Select(error => error.Description)));
            }

            using (var scope = provider.CreateScope())
            {
                await DbSeeder.SeedConfiguredAccountsAsync(scope.ServiceProvider);
            }

            using (var verifyScope = provider.CreateScope())
            {
                var serviceProvider = verifyScope.ServiceProvider;
                var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();
                var context = serviceProvider.GetRequiredService<ApplicationDbContext>();
                var manager = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.ManagerEmail);
                var employee = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.EmployeeEmail);

                Assert.NotNull(manager);
                Assert.NotNull(employee);
                Assert.Equal(existingManager.Id, manager.Id);
                Assert.Equal("existing-manager", manager.UserName);
                Assert.False(manager.EmailConfirmed);
                Assert.True(await userManager.CheckPasswordAsync(manager, existingPassword));
                Assert.True(await userManager.IsInRoleAsync(manager, "Manager"));
                Assert.True(employee.EmailConfirmed);
                Assert.Equal(employee.Email, employee.UserName);
                Assert.True(await userManager.CheckPasswordAsync(employee, employeePassword));
                Assert.True(await userManager.IsInRoleAsync(employee, "Employee"));
                Assert.Equal(2, await context.Employees.CountAsync());

                var managerProfile = await context.Employees
                    .SingleAsync(profile => profile.UserId == manager.Id);
                managerProfile.FirstName = "Keep";
                await context.SaveChangesAsync();
                Assert.True((await userManager.RemoveFromRoleAsync(manager, "Manager")).Succeeded);
            }

            configuration["DemoAccounts:ManagerPassword"] = "ChangedManagerPass8!";
            configuration["DemoAccounts:EmployeePassword"] = "ChangedEmployeePass8!";
            using (var scope = provider.CreateScope())
            {
                await DbSeeder.SeedConfiguredAccountsAsync(scope.ServiceProvider);
            }

            using (var verifyScope = provider.CreateScope())
            {
                var serviceProvider = verifyScope.ServiceProvider;
                var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();
                var context = serviceProvider.GetRequiredService<ApplicationDbContext>();
                var manager = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.ManagerEmail);
                var employee = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.EmployeeEmail);

                Assert.NotNull(manager);
                Assert.NotNull(employee);
                Assert.True(await userManager.CheckPasswordAsync(manager, existingPassword));
                Assert.True(await userManager.IsInRoleAsync(manager, "Manager"));
                Assert.True(await userManager.CheckPasswordAsync(employee, employeePassword));
                Assert.False(await userManager.CheckPasswordAsync(employee, "ChangedEmployeePass8!"));
                Assert.Equal(
                    "Keep",
                    await context.Employees
                        .Where(profile => profile.UserId == manager.Id)
                        .Select(profile => profile.FirstName)
                        .SingleAsync());
            }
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
    public async Task Fresh_development_seed_creates_only_the_two_requested_profiles()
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
            services.AddDbContext<ApplicationDbContext>(dbOptions =>
                dbOptions.UseSqlServer(connectionString));
            services.AddDefaultIdentity<IdentityUser>(identityOptions =>
                {
                    identityOptions.SignIn.RequireConfirmedAccount = true;
                    identityOptions.User.RequireUniqueEmail = true;
                })
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddUserValidator<AllowedAccountEmailUserValidator>();
            services.AddScoped<IUserConfirmation<IdentityUser>, AllowlistedAccountConfirmation>();
            using var provider = services.BuildServiceProvider();

            await DbSeeder.SeedAsync(provider);

            await using var verifyScope = provider.CreateAsyncScope();
            var context = verifyScope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var userManager = verifyScope.ServiceProvider
                .GetRequiredService<UserManager<IdentityUser>>();
            var users = await context.Users
                .AsNoTracking()
                .OrderBy(user => user.Email)
                .ToListAsync();
            var profiles = await context.Employees
                .AsNoTracking()
                .Include(profile => profile.User)
                .ToListAsync();

            Assert.Equal(
                new[] { DemoAccountEmailPolicy.EmployeeEmail, DemoAccountEmailPolicy.ManagerEmail }
                    .OrderBy(email => email, StringComparer.Ordinal),
                users.Select(user => user.Email).OrderBy(email => email, StringComparer.Ordinal));
            Assert.Equal(2, profiles.Count);
            Assert.Contains(profiles, profile =>
                profile.User.Email == DemoAccountEmailPolicy.ManagerEmail &&
                profile.FirstName == "Janja" &&
                profile.LastName == "Katic");
            Assert.Contains(profiles, profile =>
                profile.User.Email == DemoAccountEmailPolicy.EmployeeEmail &&
                profile.FirstName == "Eugen" &&
                profile.LastName == "Kovac");
            Assert.Empty(await context.WorkLogs.ToListAsync());
            Assert.Empty(await context.LeaveRequests.ToListAsync());

            var manager = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.ManagerEmail);
            var employee = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.EmployeeEmail);
            Assert.NotNull(manager);
            Assert.NotNull(employee);
            Assert.True(await userManager.CheckPasswordAsync(manager, managerPassword));
            Assert.True(await userManager.CheckPasswordAsync(employee, employeePassword));
            Assert.True(DemoAccountEmailPolicy.CanSignIn(manager));
            Assert.True(DemoAccountEmailPolicy.CanSignIn(employee));
        }
        finally
        {
            await using var cleanupContext = new ApplicationDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Development_seeder_removes_legacy_demo_data_and_preserves_unrelated_users()
    {
        var connectionString = GetTestConnectionString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;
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
        services.AddDbContext<ApplicationDbContext>(dbOptions =>
            dbOptions.UseSqlServer(connectionString));
        services.AddDefaultIdentity<IdentityUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        using var provider = services.BuildServiceProvider();

        try
        {
            string managerId;
            string employeeId;
            string unrelatedUserId;
            string dev1Id;
            string dev2Id;
            string[] legacyEmails =
            [
                "maja.kovac@workpulse.test",
                "luka.babic@workpulse.test",
                "ana.horvat@workpulse.test",
                "ivan.maric@workpulse.test",
                "petra.novak@workpulse.test"
            ];
            await using (var setupScope = provider.CreateAsyncScope())
            {
                var context = setupScope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();
                await context.Database.EnsureCreatedAsync();
                var department = new Department
                {
                    Name = "Software Engineering",
                    Code = "ENG"
                };
                context.Departments.Add(department);
                var annualLeave = new LeaveType
                {
                    Name = "Paid Annual Vacation",
                    DeductsFromVacation = true,
                    RequiresApproval = true
                };
                context.LeaveTypes.Add(annualLeave);
                await context.SaveChangesAsync();

                var setupUserManager = setupScope.ServiceProvider
                    .GetRequiredService<UserManager<IdentityUser>>();
                var legacyUsers = new List<IdentityUser>();
                foreach (var email in legacyEmails)
                {
                    var user = new IdentityUser
                    {
                        UserName = email,
                        Email = email,
                        EmailConfirmed = false
                    };
                    Assert.True((await setupUserManager.CreateAsync(user)).Succeeded);
                    legacyUsers.Add(user);
                }

                var dev1User = new IdentityUser { UserName = "dev1" };
                var dev2User = new IdentityUser { UserName = "dev2" };
                Assert.True((await setupUserManager.CreateAsync(dev1User)).Succeeded);
                Assert.True((await setupUserManager.CreateAsync(dev2User)).Succeeded);
                dev1Id = dev1User.Id;
                dev2Id = dev2User.Id;

                var managerAlias = new IdentityUser
                {
                    UserName = "manager@workplus.local",
                    Email = "manager@workplus.local",
                    EmailConfirmed = true
                };
                var employeeAlias = new IdentityUser
                {
                    UserName = "employee@workplus.local",
                    Email = "employee@workplus.local",
                    EmailConfirmed = true
                };
                var unrelatedUser = new IdentityUser
                {
                    UserName = "unrelated@example.test",
                    Email = "unrelated@example.test",
                    EmailConfirmed = true
                };
                Assert.True((await setupUserManager.CreateAsync(managerAlias)).Succeeded);
                Assert.True((await setupUserManager.CreateAsync(employeeAlias)).Succeeded);
                Assert.True((await setupUserManager.CreateAsync(unrelatedUser)).Succeeded);
                managerId = managerAlias.Id;
                employeeId = employeeAlias.Id;
                unrelatedUserId = unrelatedUser.Id;

                var legacyNames = new[]
                {
                    ("Maja", "Kovač", "48392017460"),
                    ("Luka", "Babić", "72613590826"),
                    ("Ana", "Horvat", "51938264079"),
                    ("Ivan", "Marić", "83017462954"),
                    ("Petra", "Novak", "29465018376")
                };
                for (var index = 0; index < legacyUsers.Count; index++)
                {
                    context.Employees.Add(CreateEmployee(
                        legacyUsers[index].Id,
                        legacyNames[index].Item1,
                        legacyNames[index].Item2,
                        legacyNames[index].Item3,
                        department.Id));
                }

                var managerProfile = CreateEmployee(
                    managerAlias.Id,
                    "Old",
                    "Manager",
                    "46280173954",
                    department.Id);
                var employeeProfile = CreateEmployee(
                    employeeAlias.Id,
                    "Old",
                    "Employee",
                    "15082736495",
                    department.Id);
                var unrelatedProfile = CreateEmployee(
                    unrelatedUser.Id,
                    "Unrelated",
                    "Person",
                    "68412039572",
                    department.Id);
                var dev1Profile = CreateEmployee(
                    dev1User.Id,
                    "Dev",
                    "One",
                    "00000000001",
                    department.Id);
                var dev2Profile = CreateEmployee(
                    dev2User.Id,
                    "Dev",
                    "Two",
                    "00000000002",
                    department.Id);
                context.Employees.AddRange(
                    managerProfile,
                    employeeProfile,
                    unrelatedProfile,
                    dev1Profile,
                    dev2Profile);
                await context.SaveChangesAsync();

                context.WorkLogs.AddRange(
                    new WorkLog
                    {
                        EmployeeId = managerProfile.Id,
                        Date = new DateOnly(2026, 12, 1),
                        StartTime = new TimeOnly(8, 0),
                        EndTime = new TimeOnly(16, 0),
                        Note = "Retained manager work"
                    },
                    new WorkLog
                    {
                        EmployeeId = unrelatedProfile.Id,
                        Date = new DateOnly(2026, 12, 2),
                        StartTime = new TimeOnly(8, 0),
                        EndTime = new TimeOnly(16, 0),
                        Note = "Retained unrelated work"
                    },
                    new WorkLog
                    {
                        EmployeeId = dev1Profile.Id,
                        Date = new DateOnly(2026, 12, 3),
                        StartTime = new TimeOnly(8, 0),
                        EndTime = new TimeOnly(16, 0),
                        Note = "Deleted dev1 work"
                    },
                    new WorkLog
                    {
                        EmployeeId = dev2Profile.Id,
                        Date = new DateOnly(2026, 12, 4),
                        StartTime = new TimeOnly(8, 0),
                        EndTime = new TimeOnly(16, 0),
                        Note = "Deleted dev2 work"
                    });
                var legacyLeave = new LeaveRequest
                {
                    EmployeeId = context.Employees.Single(
                        profile => profile.UserId == legacyUsers[1].Id).Id,
                    LeaveTypeId = annualLeave.Id,
                    StartDate = new DateOnly(2027, 3, 1),
                    EndDate = new DateOnly(2027, 3, 1),
                    WorkingDaysCount = 1,
                    Status = LeaveStatus.Pending
                };
                var unrelatedLeave = new LeaveRequest
                {
                    EmployeeId = unrelatedProfile.Id,
                    LeaveTypeId = annualLeave.Id,
                    StartDate = new DateOnly(2027, 4, 1),
                    EndDate = new DateOnly(2027, 4, 1),
                    WorkingDaysCount = 1,
                    Status = LeaveStatus.Pending
                };
                var dev1Leave = new LeaveRequest
                {
                    EmployeeId = dev1Profile.Id,
                    LeaveTypeId = annualLeave.Id,
                    StartDate = new DateOnly(2027, 5, 1),
                    EndDate = new DateOnly(2027, 5, 1),
                    WorkingDaysCount = 1,
                    Status = LeaveStatus.Pending
                };
                var dev2Leave = new LeaveRequest
                {
                    EmployeeId = dev2Profile.Id,
                    LeaveTypeId = annualLeave.Id,
                    StartDate = new DateOnly(2027, 6, 1),
                    EndDate = new DateOnly(2027, 6, 1),
                    WorkingDaysCount = 1,
                    Status = LeaveStatus.Pending
                };
                context.LeaveRequests.AddRange(legacyLeave, unrelatedLeave, dev1Leave, dev2Leave);
                await context.SaveChangesAsync();
                context.Notifications.AddRange(
                    new Notification
                    {
                        RecipientUserId = legacyUsers[1].Id,
                        NotificationType = NotificationType.NewLeaveRequest,
                        Message = "Legacy notification",
                        RelatedEntityRef = $"leave-request:{legacyLeave.Id}",
                        CreatedAtUtc = DateTime.UtcNow
                    },
                    new Notification
                    {
                        RecipientUserId = unrelatedUser.Id,
                        NotificationType = NotificationType.NewLeaveRequest,
                        Message = "Notification for deleted legacy request",
                        RelatedEntityRef = $"leave-request:{legacyLeave.Id}",
                        CreatedAtUtc = DateTime.UtcNow
                    },
                    new Notification
                    {
                        RecipientUserId = unrelatedUser.Id,
                        NotificationType = NotificationType.NewLeaveRequest,
                        Message = "Unrelated notification",
                        RelatedEntityRef = $"leave-request:{unrelatedLeave.Id}",
                        CreatedAtUtc = DateTime.UtcNow
                    },
                    new Notification
                    {
                        RecipientUserId = dev1User.Id,
                        NotificationType = NotificationType.NewLeaveRequest,
                        Message = "dev1 notification",
                        RelatedEntityRef = $"leave-request:{dev1Leave.Id}",
                        CreatedAtUtc = DateTime.UtcNow
                    },
                    new Notification
                    {
                        RecipientUserId = dev2User.Id,
                        NotificationType = NotificationType.NewLeaveRequest,
                        Message = "dev2 notification",
                        RelatedEntityRef = $"leave-request:{dev2Leave.Id}",
                        CreatedAtUtc = DateTime.UtcNow
                    });
                context.DashboardWidgetPreferences.AddRange(
                    new DashboardWidgetPreference
                    {
                        UserId = legacyUsers[1].Id,
                        WidgetKey = "legacy-widget",
                        IsVisible = true
                    },
                    new DashboardWidgetPreference
                    {
                        UserId = unrelatedUser.Id,
                        WidgetKey = "unrelated-widget",
                        IsVisible = true
                    },
                    new DashboardWidgetPreference
                    {
                        UserId = dev1User.Id,
                        WidgetKey = "dev1-widget",
                        IsVisible = true
                    },
                    new DashboardWidgetPreference
                    {
                        UserId = dev2User.Id,
                        WidgetKey = "dev2-widget",
                        IsVisible = true
                    });
                await context.SaveChangesAsync();
            }

            await DbSeeder.SeedDevelopmentAccountsAsync(provider);

            await using var verifyScope = provider.CreateAsyncScope();
            var verifyContext = verifyScope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var userManager = verifyScope.ServiceProvider
                .GetRequiredService<UserManager<IdentityUser>>();
            foreach (var email in legacyEmails)
            {
                Assert.Null(await userManager.FindByEmailAsync(email));
            }

            Assert.Null(await userManager.FindByEmailAsync("manager@workplus.local"));
            Assert.Null(await userManager.FindByEmailAsync("employee@workplus.local"));
            Assert.Null(await userManager.FindByNameAsync("dev1"));
            Assert.Null(await userManager.FindByNameAsync("dev2"));
            var manager = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.ManagerEmail);
            var employee = await userManager.FindByEmailAsync(DemoAccountEmailPolicy.EmployeeEmail);
            Assert.NotNull(manager);
            Assert.NotNull(employee);
            Assert.Equal(managerId, manager.Id);
            Assert.Equal(employeeId, employee.Id);
            Assert.Equal(unrelatedUserId, (await userManager.FindByEmailAsync("unrelated@example.test"))?.Id);
            Assert.NotEqual(dev1Id, dev2Id);

            Assert.Equal(3, await verifyContext.Users.CountAsync());
            Assert.Equal(3, await verifyContext.Employees.CountAsync());
            Assert.Equal(
                0,
                await verifyContext.Employees.CountAsync(profile =>
                    legacyEmails.Contains(profile.User.Email!)));
            Assert.Equal(2, await verifyContext.WorkLogs.CountAsync());
            Assert.Equal(1, await verifyContext.LeaveRequests.CountAsync());
            Assert.Equal(1, await verifyContext.Notifications.CountAsync());
            Assert.Equal(1, await verifyContext.DashboardWidgetPreferences.CountAsync());
            Assert.Equal(
                0,
                await verifyContext.Employees.CountAsync(profile =>
                    profile.UserId == dev1Id || profile.UserId == dev2Id));
            Assert.Equal(
                "Janja",
                await verifyContext.Employees
                    .Where(profile => profile.UserId == manager.Id)
                    .Select(profile => profile.FirstName)
                    .SingleAsync());
            Assert.Equal(
                "Eugen",
                await verifyContext.Employees
                    .Where(profile => profile.UserId == employee.Id)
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
