using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Data;

public static class DbSeeder
{
    public const string ManagerEmail = "manager@workpulse.local";
    public const string EmployeeEmail = "employee@workpulse.local";

    private const string LegacyManagerEmail = "manager@workplus.local";
    private const string LegacyEmployeeEmail = "employee@workplus.local";

    private static readonly string[] LegacySeededDemoEmails =
    [
        "maja.kovac@workpulse.test",
        "luka.babic@workpulse.test",
        "ana.horvat@workpulse.test",
        "ivan.maric@workpulse.test",
        "petra.novak@workpulse.test"
    ];

    private static readonly string[] LegacySeededDemoUserNames =
    [
        "dev1",
        "dev2"
    ];

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var serviceProvider = scope.ServiceProvider;
        var context = serviceProvider.GetRequiredService<ApplicationDbContext>();

        await context.Database.MigrateAsync();
        await SeedDevelopmentDataAsync(serviceProvider);
    }

    public static async Task SeedDevelopmentDataAsync(IServiceProvider scopedServices)
    {
        var context = scopedServices.GetRequiredService<ApplicationDbContext>();
        await EnsureDemoDepartmentAsync(context);
        await EnsureLeaveTypeAsync(context, "Paid Annual Vacation", deductsFromVacation: true);
        await EnsureLeaveTypeAsync(context, "Sick Leave", deductsFromVacation: false);
        await EnsureLeaveTypeAsync(context, "Paid Personal Leave", deductsFromVacation: false);
        await EnsureLeaveTypeAsync(context, "Unpaid Leave", deductsFromVacation: false);
        await EnsureDevelopmentAccountsAsync(
            context,
            scopedServices.GetRequiredService<RoleManager<IdentityRole>>(),
            scopedServices.GetRequiredService<UserManager<IdentityUser>>(),
            scopedServices.GetRequiredService<IConfiguration>());
    }

    public static async Task SeedDevelopmentAccountsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var serviceProvider = scope.ServiceProvider;
        await EnsureDevelopmentAccountsAsync(
            serviceProvider.GetRequiredService<ApplicationDbContext>(),
            serviceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
            serviceProvider.GetRequiredService<UserManager<IdentityUser>>(),
            serviceProvider.GetRequiredService<IConfiguration>());
    }

    public static async Task SeedConfiguredAccountsAsync(IServiceProvider scopedServices)
    {
        var configuration = scopedServices.GetRequiredService<IConfiguration>();
        var managerPassword = GetRequiredPassword(configuration, "DemoAccounts:ManagerPassword");
        var employeePassword = GetRequiredPassword(configuration, "DemoAccounts:EmployeePassword");
        var context = scopedServices.GetRequiredService<ApplicationDbContext>();
        var roleManager = scopedServices.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scopedServices.GetRequiredService<UserManager<IdentityUser>>();

        await EnsureRoleAsync(roleManager, "Manager");
        await EnsureRoleAsync(roleManager, "Employee");

        var manager = await EnsureProvisionedAccountAsync(
            userManager,
            ManagerEmail,
            "Manager",
            managerPassword);
        var employee = await EnsureProvisionedAccountAsync(
            userManager,
            EmployeeEmail,
            "Employee",
            employeePassword);

        var managerProfile = await FindDevelopmentProfileAsync(context, manager);
        var employeeProfile = await FindDevelopmentProfileAsync(context, employee);
        var department = managerProfile?.Department ??
            employeeProfile?.Department ??
            await EnsureDemoDepartmentAsync(context);

        await EnsureDemoProfileAsync(
            context,
            manager,
            managerProfile,
            "Janja",
            "Katic",
            department);
        await EnsureDemoProfileAsync(
            context,
            employee,
            employeeProfile,
            "Eugen",
            "Kovac",
            department);
    }

    private static async Task EnsureDevelopmentAccountsAsync(
        ApplicationDbContext context,
        RoleManager<IdentityRole> roleManager,
        UserManager<IdentityUser> userManager,
        IConfiguration configuration)
    {
        var managerPassword = GetRequiredPassword(configuration, "DemoAccounts:ManagerPassword");
        var employeePassword = GetRequiredPassword(configuration, "DemoAccounts:EmployeePassword");

        await EnsureRoleAsync(roleManager, "Manager");
        await EnsureRoleAsync(roleManager, "Employee");

        await MoveLegacyAccountAddressAsync(
            context,
            userManager,
            LegacyManagerEmail,
            ManagerEmail);
        await MoveLegacyAccountAddressAsync(
            context,
            userManager,
            LegacyEmployeeEmail,
            EmployeeEmail);
        await RemoveLegacySeededDemoAccountsAsync(context, userManager);

        var manager = await EnsureProvisionedAccountAsync(
            userManager,
            ManagerEmail,
            "Manager",
            managerPassword);
        var employee = await EnsureProvisionedAccountAsync(
            userManager,
            EmployeeEmail,
            "Employee",
            employeePassword);

        var managerProfile = await FindDevelopmentProfileAsync(context, manager);
        var employeeProfile = await FindDevelopmentProfileAsync(context, employee);
        var department = managerProfile?.Department ??
            employeeProfile?.Department ??
            await EnsureDemoDepartmentAsync(context);

        await EnsureDevelopmentProfileAsync(
            context,
            manager,
            managerProfile,
            "Janja",
            "Katic",
            department);
        await EnsureDevelopmentProfileAsync(
            context,
            employee,
            employeeProfile,
            "Eugen",
            "Kovac",
            department);
    }

    private static string GetRequiredPassword(IConfiguration configuration, string key)
    {
        var password = configuration[key];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                $"Configure {key} in .NET User Secrets for Development or in the deployed app's environment settings before startup.");
        }

        return password;
    }

    private static async Task EnsureRoleAsync(
        RoleManager<IdentityRole> roleManager,
        string roleName)
    {
        if (await roleManager.RoleExistsAsync(roleName))
        {
            return;
        }

        var result = await roleManager.CreateAsync(new IdentityRole(roleName));
        if (!result.Succeeded && !await roleManager.RoleExistsAsync(roleName))
        {
            EnsureSucceeded(result, $"creating role '{roleName}'");
        }
    }

    private static async Task<Department> EnsureDemoDepartmentAsync(
        ApplicationDbContext context)
    {
        var department = await context.Departments
            .SingleOrDefaultAsync(item => item.Name == "WorkPulse Demo");
        if (department is null)
        {
            department = new Department
            {
                Name = "WorkPulse Demo",
                Code = "DEMO"
            };
            context.Departments.Add(department);
        }
        if (context.Entry(department).State == EntityState.Added)
        {
            await context.SaveChangesAsync();
        }

        return department;
    }

    private static async Task<LeaveType> EnsureLeaveTypeAsync(
        ApplicationDbContext context,
        string name,
        bool deductsFromVacation)
    {
        var leaveType = await context.LeaveTypes
            .SingleOrDefaultAsync(item => item.Name == name);
        if (leaveType is null)
        {
            leaveType = new LeaveType
            {
                Name = name,
                DeductsFromVacation = deductsFromVacation,
                RequiresApproval = true
            };
            context.LeaveTypes.Add(leaveType);
        }
        else
        {
            leaveType.DeductsFromVacation = deductsFromVacation;
            leaveType.RequiresApproval = true;
        }

        await context.SaveChangesAsync();
        return leaveType;
    }

    private static async Task<IdentityUser> EnsureProvisionedAccountAsync(
        UserManager<IdentityUser> userManager,
        string email,
        string role,
        string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new IdentityUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };
            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                var existingUser = await userManager.FindByEmailAsync(email);
                if (existingUser is null)
                {
                    EnsureSucceeded(createResult, $"creating development account '{email}'");
                }

                user = existingUser!;
            }
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            EnsureSucceeded(
                await userManager.AddToRoleAsync(user, role),
                $"adding account '{email}' to role '{role}'");
        }

        return user;
    }

    private static async Task MoveLegacyAccountAddressAsync(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        string legacyEmail,
        string currentEmail)
    {
        var legacyUser = await userManager.FindByEmailAsync(legacyEmail);
        if (legacyUser is null)
        {
            return;
        }

        var currentUser = await userManager.FindByEmailAsync(currentEmail);
        if (currentUser is not null)
        {
            await DeleteUserAndOwnedDataAsync(context, userManager, legacyUser);
            return;
        }

        EnsureSucceeded(
            await userManager.SetEmailAsync(legacyUser, currentEmail),
            $"migrating development account email '{legacyEmail}'");
        EnsureSucceeded(
            await userManager.SetUserNameAsync(legacyUser, currentEmail),
            $"migrating development account username '{legacyEmail}'");
    }

    private static async Task RemoveLegacySeededDemoAccountsAsync(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager)
    {
        foreach (var email in LegacySeededDemoEmails)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user is not null)
            {
                await DeleteUserAndOwnedDataAsync(context, userManager, user);
            }
        }

        foreach (var userName in LegacySeededDemoUserNames)
        {
            var user = await userManager.FindByNameAsync(userName);
            if (user is not null)
            {
                await DeleteUserAndOwnedDataAsync(context, userManager, user);
            }
        }
    }

    private static async Task DeleteUserAndOwnedDataAsync(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        IdentityUser user)
    {
        var employeeIds = await context.Employees
            .Where(profile => profile.UserId == user.Id)
            .Select(profile => profile.Id)
            .ToArrayAsync();
        var leaveRequestIds = await context.LeaveRequests
            .Where(request => employeeIds.Contains(request.EmployeeId))
            .Select(request => request.Id)
            .ToArrayAsync();
        var leaveReferences = leaveRequestIds
            .Select(id => $"leave-request:{id}")
            .ToArray();
        var notifications = await context.Notifications
            .Where(notification =>
                notification.RecipientUserId == user.Id ||
                (notification.RelatedEntityRef != null &&
                 leaveReferences.Contains(notification.RelatedEntityRef)))
            .ToListAsync();
        var preferences = await context.DashboardWidgetPreferences
            .Where(preference => preference.UserId == user.Id)
            .ToListAsync();
        var reviewedRequests = await context.LeaveRequests
            .Where(request =>
                request.ReviewedByUserId == user.Id &&
                !employeeIds.Contains(request.EmployeeId))
            .ToListAsync();
        var profiles = await context.Employees
            .Where(profile => profile.UserId == user.Id)
            .ToListAsync();

        context.Notifications.RemoveRange(notifications);
        context.DashboardWidgetPreferences.RemoveRange(preferences);
        context.Employees.RemoveRange(profiles);
        foreach (var request in reviewedRequests)
        {
            request.ReviewedByUserId = null;
        }

        await context.SaveChangesAsync();
        EnsureSucceeded(
            await userManager.DeleteAsync(user),
            $"deleting legacy development account '{user.Email}'");
    }

    private static Task<Employee?> FindDevelopmentProfileAsync(
        ApplicationDbContext context,
        IdentityUser user) =>
        context.Employees
            .Include(profile => profile.Department)
            .SingleOrDefaultAsync(profile => profile.UserId == user.Id);

    private static async Task EnsureDemoProfileAsync(
        ApplicationDbContext context,
        IdentityUser user,
        Employee? profile,
        string firstName,
        string lastName,
        Department department)
    {
        if (profile is not null)
        {
            return;
        }

        profile = new Employee
        {
            UserId = user.Id,
            OIB = await CreateDevelopmentOibAsync(context, user.Email!),
            FirstName = firstName,
            LastName = lastName,
            DepartmentId = department.Id,
            TotalVacationDays = 20
        };
        context.Employees.Add(profile);
        await context.SaveChangesAsync();
    }

    private static async Task EnsureDevelopmentProfileAsync(
        ApplicationDbContext context,
        IdentityUser user,
        Employee? profile,
        string firstName,
        string lastName,
        Department department)
    {
        if (profile is null)
        {
            profile = new Employee
            {
                UserId = user.Id,
                OIB = await CreateDevelopmentOibAsync(context, user.Email!),
                TotalVacationDays = 20
            };
            context.Employees.Add(profile);
        }

        profile.FirstName = firstName;
        profile.LastName = lastName;
        profile.DepartmentId = department.Id;
        await context.SaveChangesAsync();
    }

    private static async Task<string> CreateDevelopmentOibAsync(
        ApplicationDbContext context,
        string accountName)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(accountName));
        var initialValue = BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(0, 8))
            % 10_000_000_000UL;
        for (ulong offset = 0; offset < 10_000; offset++)
        {
            var firstTenDigits = ((initialValue + offset) % 10_000_000_000UL)
                .ToString("D10", CultureInfo.InvariantCulture);
            for (var checkDigit = 0; checkDigit <= 9; checkDigit++)
            {
                var candidate = firstTenDigits + checkDigit.ToString(CultureInfo.InvariantCulture);
                if (OibValidator.IsValidOib(candidate) &&
                    !await context.Employees.AnyAsync(employee => employee.OIB == candidate))
                {
                    return candidate;
                }
            }
        }

        throw new InvalidOperationException(
            "Could not allocate a unique 11-digit synthetic OIB for a demo profile.");
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed {operation}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
        }
    }
}
