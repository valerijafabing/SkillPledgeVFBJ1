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
    private const string SeededLukaEmail = "luka.babic@workpulse.test";
    private const string SeededLukaOib = "72613590826";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var serviceProvider = scope.ServiceProvider;
        var context = serviceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DevelopmentAccountSeeder");

        await context.Database.MigrateAsync();
        var hadEmployeeRecords = await context.Employees.AnyAsync();

        if (hadEmployeeRecords)
        {
            await EnsureDevelopmentAccountsAsync(
                context,
                roleManager,
                userManager,
                configuration,
                logger);
            return;
        }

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
            SeededLukaEmail,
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
            totalVacationDays: 26);
        var dev1 = await EnsureEmployeeAsync(
            context,
            dev1User,
            "Luka",
            "Babić",
            SeededLukaOib,
            engineering,
            totalVacationDays: 22);
        var dev2 = await EnsureEmployeeAsync(
            context,
            dev2User,
            "Ana",
            "Horvat",
            "51938264079",
            engineering,
            totalVacationDays: 20);
        var fin1 = await EnsureEmployeeAsync(
            context,
            fin1User,
            "Ivan",
            "Marić",
            "83017462954",
            financeHr,
            totalVacationDays: 25);
        var fin2 = await EnsureEmployeeAsync(
            context,
            fin2User,
            "Petra",
            "Novak",
            "29465018376",
            productDesign,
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

        await EnsureDevelopmentAccountsAsync(
            context,
            roleManager,
            userManager,
            configuration,
            logger);
    }

    public static async Task SeedDevelopmentAccountsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var serviceProvider = scope.ServiceProvider;
        await EnsureDevelopmentAccountsAsync(
            serviceProvider.GetRequiredService<ApplicationDbContext>(),
            serviceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
            serviceProvider.GetRequiredService<UserManager<IdentityUser>>(),
            serviceProvider.GetRequiredService<IConfiguration>(),
            serviceProvider.GetRequiredService<ILoggerFactory>()
                .CreateLogger("DevelopmentAccountSeeder"));
    }

    private static async Task EnsureDevelopmentAccountsAsync(
        ApplicationDbContext context,
        RoleManager<IdentityRole> roleManager,
        UserManager<IdentityUser> userManager,
        IConfiguration configuration,
        ILogger logger)
    {
        await EnsureRoleAsync(roleManager, "Manager");
        await EnsureRoleAsync(roleManager, "Employee");
        var managerAccount = await EnsureProvisionedAccountAsync(
            userManager,
            configuration["DemoAccounts:ManagerPassword"],
            "manager@workplus.local",
            "Manager",
            logger);
        var employeeAccount = await EnsureProvisionedAccountAsync(
            userManager,
            configuration["DemoAccounts:EmployeePassword"],
            "employee@workpulse.local",
            "Employee",
            logger);
        var lukaAccount = await EnsureDemoUserAsync(
            userManager,
            SeededLukaEmail,
            "Employee");

        var managerProfile = managerAccount is null
            ? null
            : await FindDevelopmentProfileAsync(context, managerAccount);
        var employeeProfile = employeeAccount is null
            ? null
            : await FindDevelopmentProfileAsync(context, employeeAccount);
        var lukaProfile = await FindDevelopmentProfileAsync(context, lukaAccount);
        if (lukaProfile is null)
        {
            lukaProfile = await context.Employees
                .Include(profile => profile.Department)
                .SingleOrDefaultAsync(profile => profile.OIB == SeededLukaOib);
            if (lukaProfile is not null &&
                (lukaProfile.FirstName != "Luka" || lukaProfile.LastName != "Babić"))
            {
                throw new InvalidOperationException(
                    "The seeded Luka OIB is already assigned to a different employee profile.");
            }
        }

        var developmentDepartment = lukaProfile?.Department ??
            managerProfile?.Department ??
            employeeProfile?.Department ??
            await EnsureDevelopmentDepartmentAsync(context);

        if (managerAccount is not null)
        {
            if (managerProfile is null)
            {
                managerProfile = await CreateDevelopmentProfileAsync(
                    context,
                    managerAccount,
                    "Manager",
                    developmentDepartment);
            }
            else
            {
                managerProfile.DepartmentId = developmentDepartment.Id;
            }
        }

        if (employeeAccount is not null)
        {
            if (employeeProfile is null)
            {
                employeeProfile = await CreateDevelopmentProfileAsync(
                    context,
                    employeeAccount,
                    "Employee",
                    developmentDepartment);
            }
            else
            {
                employeeProfile.DepartmentId = developmentDepartment.Id;
            }
        }

        if (lukaProfile is null)
        {
            await EnsureEmployeeAsync(
                context,
                lukaAccount,
                "Luka",
                "Babić",
                SeededLukaOib,
                developmentDepartment,
                totalVacationDays: 22);
        }
        else
        {
            await context.SaveChangesAsync();
        }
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
                EmailConfirmed = false
            };
            var createResult = await userManager.CreateAsync(user);
            EnsureSucceeded(createResult, $"creating demo user '{email}'");
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            var roleResult = await userManager.AddToRoleAsync(user, role);
            EnsureSucceeded(roleResult, $"adding demo user '{email}' to role '{role}'");
        }

        return user;
    }

    private static async Task<IdentityUser?> EnsureProvisionedAccountAsync(
        UserManager<IdentityUser> userManager,
        string? password,
        string email,
        string role,
        ILogger logger)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning(
                    "Development account {Email} was not created because DemoAccounts:{Role}Password is not configured.",
                    email,
                    role);
                return null;
            }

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
                    return null;
                }

                user = existingUser;
            }
        }
        if (!string.IsNullOrWhiteSpace(password) &&
            !await userManager.HasPasswordAsync(user))
        {
            var addPasswordResult = await userManager.AddPasswordAsync(user, password);
            EnsureSucceeded(
                addPasswordResult,
                $"setting the initial password for development account '{email}'");
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            var roleResult = await userManager.AddToRoleAsync(user, role);
            EnsureSucceeded(roleResult, $"adding development account '{email}' to role '{role}'");
        }

        return user;
    }

    private static async Task<Department> EnsureDevelopmentDepartmentAsync(
        ApplicationDbContext context)
    {
        var department = await context.Departments
            .SingleOrDefaultAsync(item => item.Name == "WorkPulse Demo");
        if (department is not null)
        {
            return department;
        }

        department = new Department
        {
            Name = "WorkPulse Demo",
            Code = "DEMO"
        };
        context.Departments.Add(department);
        await context.SaveChangesAsync();
        return department;
    }

    private static Task<Employee?> FindDevelopmentProfileAsync(
        ApplicationDbContext context,
        IdentityUser user) =>
        context.Employees
            .Include(item => item.Department)
            .SingleOrDefaultAsync(item => item.UserId == user.Id);

    private static async Task<Employee> CreateDevelopmentProfileAsync(
        ApplicationDbContext context,
        IdentityUser user,
        string role,
        Department department)
    {
        var profile = new Employee
        {
            UserId = user.Id,
            FirstName = "Demo",
            LastName = role,
            OIB = await CreateDevelopmentOibAsync(context, user.Email ?? user.UserName ?? role),
            TotalVacationDays = 20,
            DepartmentId = department.Id,
            Department = department
        };
        context.Employees.Add(profile);
        await context.SaveChangesAsync();
        return profile;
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
            "Could not allocate a unique 11-digit synthetic OIB for a Development demo profile.");
    }

    private static async Task<Employee> EnsureEmployeeAsync(
        ApplicationDbContext context,
        IdentityUser user,
        string firstName,
        string lastName,
        string oib,
        Department department,
        int totalVacationDays)
    {
        if (!OibValidator.IsValidOib(oib))
        {
            throw new InvalidOperationException($"Demo OIB '{oib}' must contain exactly 11 digits.");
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
