using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Data;

public static class DbSeeder
{
    private const string DemoPassword = "Demo!2026";
    private const string Dev2SyntheticOib = "22222222226";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var serviceProvider = scope.ServiceProvider;
        var context = serviceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();

        await context.Database.MigrateAsync();

        await EnsureRoleAsync(roleManager, "Manager");
        await EnsureRoleAsync(roleManager, "Employee");

        var engineering = await EnsureDepartmentAsync(context, "Software Engineering", "ENG");
        await EnsureDepartmentAsync(context, "Finance & HR", "FIN");
        var annualVacation = await EnsureLeaveTypeAsync(
            context,
            "Paid Annual Vacation",
            deductsFromVacation: true);
        await EnsureLeaveTypeAsync(context, "Sick Leave", deductsFromVacation: false);
        await EnsureLeaveTypeAsync(context, "Paid Personal Leave", deductsFromVacation: false);
        await EnsureLeaveTypeAsync(context, "Unpaid Leave", deductsFromVacation: false);

        var managerUser = await EnsureDemoUserAsync(
            userManager,
            "manager@workpulse.local",
            "Manager");
        var dev1User = await EnsureDemoUserAsync(
            userManager,
            "dev1@workpulse.local",
            "Employee");
        var dev2User = await EnsureDemoUserAsync(
            userManager,
            "dev2@workpulse.local",
            "Employee");

        var manager = await EnsureEmployeeAsync(
            context,
            managerUser,
            "Maja",
            "Kovač",
            "65220720635",
            engineering,
            isManager: true,
            totalVacationDays: 25);
        var dev1 = await EnsureEmployeeAsync(
            context,
            dev1User,
            "Dev",
            "One",
            "11111111119",
            engineering,
            isManager: false,
            totalVacationDays: 22);
        var dev2 = await EnsureEmployeeAsync(
            context,
            dev2User,
            "Dev",
            "Two",
            Dev2SyntheticOib,
            engineering,
            isManager: false,
            totalVacationDays: 20);

        await EnsureSampleDataAsync(context, manager, dev1, dev2, annualVacation);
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
        EnsureSucceeded(result, $"creating role '{roleName}'");
    }

    private static async Task<Department> EnsureDepartmentAsync(
        ApplicationDbContext context,
        string name,
        string code)
    {
        var department = await context.Departments
            .SingleOrDefaultAsync(item => item.Name == name);
        if (department is null)
        {
            department = new Department { Name = name, Code = code };
            context.Departments.Add(department);
            await context.SaveChangesAsync();
        }
        else
        {
            department.Code = code;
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
            await context.SaveChangesAsync();
        }
        else
        {
            leaveType.DeductsFromVacation = deductsFromVacation;
            leaveType.RequiresApproval = true;
        }

        return leaveType;
    }

    private static async Task<IdentityUser> EnsureDemoUserAsync(
        UserManager<IdentityUser> userManager,
        string email,
        string role)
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

    private static async Task<Employee> EnsureEmployeeAsync(
        ApplicationDbContext context,
        IdentityUser user,
        string firstName,
        string lastName,
        string oib,
        Department department,
        bool isManager,
        int totalVacationDays)
    {
        if (!OibValidator.IsValidOib(oib))
        {
            throw new InvalidOperationException($"Demo OIB '{oib}' failed checksum validation.");
        }

        var employee = await context.Employees
            .SingleOrDefaultAsync(item => item.UserId == user.Id);
        if (employee is null)
        {
            employee = new Employee { UserId = user.Id };
            context.Employees.Add(employee);
        }

        employee.FirstName = firstName;
        employee.LastName = lastName;
        employee.OIB = oib;
        employee.IsManager = isManager;
        employee.TotalVacationDays = totalVacationDays;
        employee.Department = department;

        await context.SaveChangesAsync();
        return employee;
    }

    private static async Task EnsureSampleDataAsync(
        ApplicationDbContext context,
        Employee manager,
        Employee dev1,
        Employee dev2,
        LeaveType annualVacation)
    {
        await EnsureWorkLogAsync(
            context,
            manager,
            new DateOnly(2026, 12, 8),
            new TimeOnly(8, 30),
            new TimeOnly(16, 30),
            "Sprint planning");
        await EnsureWorkLogAsync(
            context,
            dev1,
            new DateOnly(2026, 12, 8),
            new TimeOnly(8, 0),
            new TimeOnly(18, 0),
            "Ten-hour shift demonstrating overtime");
        await EnsureWorkLogAsync(
            context,
            dev2,
            new DateOnly(2026, 12, 9),
            new TimeOnly(9, 0),
            new TimeOnly(17, 0),
            "Feature development");

        await EnsureLeaveRequestAsync(
            context,
            dev1,
            annualVacation,
            new DateOnly(2027, 1, 11),
            new DateOnly(2027, 1, 13),
            LeaveStatus.Approved);
        await EnsureLeaveRequestAsync(
            context,
            dev2,
            annualVacation,
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 3),
            LeaveStatus.Pending);
    }

    private static async Task EnsureWorkLogAsync(
        ApplicationDbContext context,
        Employee employee,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        string note)
    {
        var exists = await context.WorkLogs.AnyAsync(log =>
            log.EmployeeId == employee.Id &&
            log.Date == date &&
            log.StartTime == startTime &&
            log.EndTime == endTime &&
            log.Note == note);
        if (exists)
        {
            return;
        }

        context.WorkLogs.Add(new WorkLog
        {
            EmployeeId = employee.Id,
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            Note = note
        });
        await context.SaveChangesAsync();
    }

    private static async Task EnsureLeaveRequestAsync(
        ApplicationDbContext context,
        Employee employee,
        LeaveType leaveType,
        DateOnly startDate,
        DateOnly endDate,
        LeaveStatus status)
    {
        var exists = await context.LeaveRequests.AnyAsync(request =>
            request.EmployeeId == employee.Id &&
            request.LeaveTypeId == leaveType.Id &&
            request.StartDate == startDate &&
            request.EndDate == endDate);
        if (exists)
        {
            return;
        }

        context.LeaveRequests.Add(new LeaveRequest
        {
            EmployeeId = employee.Id,
            LeaveTypeId = leaveType.Id,
            StartDate = startDate,
            EndDate = endDate,
            WorkingDaysCount = LeaveRequest.CalculateWorkingDays(startDate, endDate),
            Status = status
        });
        await context.SaveChangesAsync();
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
