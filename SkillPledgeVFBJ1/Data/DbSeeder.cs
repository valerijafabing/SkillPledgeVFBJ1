using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Helpers;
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

        if (await context.Employees.AnyAsync())
        {
            return;
        }

        await EnsureRoleAsync(roleManager, "Manager");
        await EnsureRoleAsync(roleManager, "Employee");

        var engineering = await EnsureDepartmentAsync(context, "Software Engineering", "ENG");
        var financeHr = await EnsureDepartmentAsync(context, "Finance & HR", "FIN");
        var productDesign = await EnsureDepartmentAsync(context, "Product & Design", "PD");
        var annualVacation = await EnsureLeaveTypeAsync(
            context,
            "Paid Annual Vacation",
            deductsFromVacation: true);
        var sickLeave = await EnsureLeaveTypeAsync(
            context,
            "Sick Leave",
            deductsFromVacation: false);
        await EnsureLeaveTypeAsync(context, "Paid Personal Leave", deductsFromVacation: false);
        await EnsureLeaveTypeAsync(context, "Unpaid Leave", deductsFromVacation: false);

        var managerUser = await EnsureDemoUserAsync(
            userManager,
            "maja.kovac@workpulse.test",
            "Manager");
        var dev1User = await EnsureDemoUserAsync(
            userManager,
            "luka.babic@workpulse.test",
            "Employee");
        var dev2User = await EnsureDemoUserAsync(
            userManager,
            "ana.horvat@workpulse.test",
            "Employee");
        var fin1User = await EnsureDemoUserAsync(
            userManager,
            "ivan.maric@workpulse.test",
            "Manager");
        var fin2User = await EnsureDemoUserAsync(
            userManager,
            "petra.novak@workpulse.test",
            "Employee");

        var manager = await EnsureEmployeeAsync(
            context,
            managerUser,
            "Maja",
            "Kovač",
            "48392017460",
            engineering,
            isManager: true,
            totalVacationDays: 26);
        var dev1 = await EnsureEmployeeAsync(
            context,
            dev1User,
            "Luka",
            "Babić",
            "72613590826",
            engineering,
            isManager: false,
            totalVacationDays: 22);
        var dev2 = await EnsureEmployeeAsync(
            context,
            dev2User,
            "Ana",
            "Horvat",
            "51938264079",
            engineering,
            isManager: false,
            totalVacationDays: 20);
        var fin1 = await EnsureEmployeeAsync(
            context,
            fin1User,
            "Ivan",
            "Marić",
            "83017462954",
            financeHr,
            isManager: true,
            totalVacationDays: 25);
        var fin2 = await EnsureEmployeeAsync(
            context,
            fin2User,
            "Petra",
            "Novak",
            "29465018376",
            productDesign,
            isManager: false,
            totalVacationDays: 20);

        await EnsureSampleDataAsync(
            context,
            manager,
            dev1,
            dev2,
            fin1,
            fin2,
            annualVacation,
            sickLeave);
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
        Employee fin1,
        Employee fin2,
        LeaveType annualVacation,
        LeaveType sickLeave)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        await EnsureWorkLogAsync(
            context,
            manager,
            today.AddDays(-1),
            new TimeOnly(8, 30),
            new TimeOnly(16, 30),
            "Sprint planning");
        await EnsureWorkLogAsync(
            context,
            dev1,
            today.AddDays(-2),
            new TimeOnly(8, 0),
            new TimeOnly(17, 30),
            "Nine-and-a-half-hour shift demonstrating 1.5 hours of overtime");
        await EnsureWorkLogAsync(
            context,
            dev2,
            today.AddDays(-3),
            new TimeOnly(8, 0),
            new TimeOnly(18, 30),
            "Ten-and-a-half-hour shift demonstrating 2.5 hours of overtime");
        await EnsureWorkLogAsync(
            context,
            fin1,
            today.AddDays(-4),
            new TimeOnly(9, 0),
            new TimeOnly(17, 0),
            "Monthly reporting");
        await EnsureWorkLogAsync(
            context,
            fin2,
            today.AddDays(-5),
            new TimeOnly(8, 30),
            new TimeOnly(16, 30),
            "Payroll review");
        await EnsureWorkLogAsync(
            context,
            dev1,
            today.AddDays(-7),
            new TimeOnly(9, 0),
            new TimeOnly(17, 30),
            "Code review and testing");
        await EnsureWorkLogAsync(
            context,
            dev2,
            today.AddDays(-9),
            new TimeOnly(8, 0),
            new TimeOnly(16, 0),
            "Feature development");
        await EnsureWorkLogAsync(
            context,
            fin1,
            today.AddDays(-12),
            new TimeOnly(8, 30),
            new TimeOnly(18, 0),
            "Quarterly close demonstrating 1.5 hours of overtime");

        await EnsureLeaveRequestAsync(
            context,
            dev1,
            annualVacation,
            new DateOnly(2027, 1, 11),
            new DateOnly(2027, 1, 13),
            LeaveStatus.Approved);
        await EnsureLeaveRequestAsync(
            context,
            fin2,
            sickLeave,
            new DateOnly(2027, 2, 8),
            new DateOnly(2027, 2, 9),
            LeaveStatus.Approved);
        await EnsureLeaveRequestAsync(
            context,
            dev1,
            annualVacation,
            new DateOnly(2027, 3, 15),
            new DateOnly(2027, 3, 17),
            LeaveStatus.Pending);
        await EnsureLeaveRequestAsync(
            context,
            dev2,
            annualVacation,
            new DateOnly(2027, 3, 16),
            new DateOnly(2027, 3, 18),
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
