using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Data;

public static class DbSeeder
{
    private const string DemoPassword = "Demo!2026";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var serviceProvider = scope.ServiceProvider;
        var context = serviceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();

        await context.Database.MigrateAsync();

        var isDatabaseEmpty = !await context.Users.AnyAsync();
        await EnsureRoleAsync(roleManager, "Manager");
        await EnsureRoleAsync(roleManager, "Employee");

        var manager = await EnsureDemoUserAsync(userManager, "manager@workpulse.local", "Manager", isDatabaseEmpty);
        var employee = await EnsureDemoUserAsync(userManager, "employee@workpulse.local", "Employee", isDatabaseEmpty);

        if (!isDatabaseEmpty)
        {
            return;
        }

        if (manager is null || employee is null)
        {
            throw new InvalidOperationException("Demo users could not be created for the empty database.");
        }

        var managerProfile = CreateProfile(manager, "Maja", "Kovač", "12345678901", "Engineering", isManager: true, teamSize: 4);
        var employeeProfile = CreateProfile(employee, "Luka", "Novak", "10987654321", "Engineering");
        context.EmployeeProfiles.AddRange(managerProfile, employeeProfile);
        await context.SaveChangesAsync();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        context.WorkLogs.AddRange(
            new WorkLog { EmployeeProfile = managerProfile, Date = today.AddDays(-2), StartTime = new TimeOnly(8, 30), EndTime = new TimeOnly(16, 30), Note = "Sprint planning" },
            new WorkLog { EmployeeProfile = managerProfile, Date = today.AddDays(-1), StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0), Note = "Code review" },
            new WorkLog { EmployeeProfile = employeeProfile, Date = today.AddDays(-2), StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0), Note = "Feature development" },
            new WorkLog { EmployeeProfile = employeeProfile, Date = today.AddDays(-1), StartTime = new TimeOnly(8, 45), EndTime = new TimeOnly(16, 45), Note = "Testing and fixes" });
        context.LeaveRequests.AddRange(
            new LeaveRequest { EmployeeProfile = employeeProfile, StartDate = today.AddDays(14), EndDate = today.AddDays(16), WorkingDaysCount = 3 },
            new LeaveRequest { EmployeeProfile = managerProfile, StartDate = today.AddDays(30), EndDate = today.AddDays(31), WorkingDaysCount = 2, Status = LeaveStatus.Approved, ReviewedByUserId = manager.Id });
        await context.SaveChangesAsync();
    }

    private static async Task EnsureRoleAsync(RoleManager<IdentityRole> roleManager, string roleName)
    {
        if (await roleManager.RoleExistsAsync(roleName))
        {
            return;
        }

        var result = await roleManager.CreateAsync(new IdentityRole(roleName));
        EnsureSucceeded(result, $"creating role '{roleName}'");
    }

    private static async Task<IdentityUser?> EnsureDemoUserAsync(
        UserManager<IdentityUser> userManager,
        string email,
        string role,
        bool createIfMissing)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            if (!createIfMissing)
            {
                return null;
            }

            user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            var createResult = await userManager.CreateAsync(user, DemoPassword);
            EnsureSucceeded(createResult, $"creating demo user '{email}'");
        }
        else if (string.IsNullOrEmpty(user.PasswordHash))
        {
            var passwordResult = await userManager.AddPasswordAsync(user, DemoPassword);
            EnsureSucceeded(passwordResult, $"adding a password to demo user '{email}'");
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            var roleResult = await userManager.AddToRoleAsync(user, role);
            EnsureSucceeded(roleResult, $"adding demo user '{email}' to role '{role}'");
        }

        return user;
    }

    private static EmployeeProfile CreateProfile(
        IdentityUser user,
        string firstName,
        string lastName,
        string oib,
        string department,
        bool isManager = false,
        int teamSize = 0)
    {
        return new EmployeeProfile
        {
            UserId = user.Id,
            FirstName = firstName,
            LastName = lastName,
            OIB = oib,
            Department = department,
            IsManager = isManager,
            TeamSize = teamSize
        };
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(error => error.Description));
            throw new InvalidOperationException($"Failed while {operation}: {errors}");
        }
    }
}
