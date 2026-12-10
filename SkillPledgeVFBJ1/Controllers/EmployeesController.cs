using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public class EmployeesController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    RoleManager<IdentityRole> roleManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? search, int? departmentId, string sort = "name")
    {
        if (!User.IsInRole("Manager"))
        {
            var employee = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
            return employee is null
                ? NotFound()
                : RedirectToAction(nameof(Details), new { id = employee.EmployeeId });
        }

        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        if (departmentId.HasValue && departmentId.Value != manager.DepartmentId)
        {
            return NotFound();
        }

        var departments = await context.Departments
            .AsNoTracking()
            .Where(department => department.Id == manager.DepartmentId)
            .OrderBy(department => department.Name)
            .ToListAsync();

        IQueryable<Employee> employeeQuery = context.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == manager.DepartmentId)
            .Include(employee => employee.Department)
            .Include(employee => employee.WorkLogs)
            .Include(employee => employee.LeaveRequests)
                .ThenInclude(request => request.LeaveType);

        var searchTerm = search?.Trim();
        if (!string.IsNullOrEmpty(searchTerm))
        {
            employeeQuery = employeeQuery.Where(profile =>
                profile.FirstName.Contains(searchTerm) ||
                profile.LastName.Contains(searchTerm) ||
                profile.OIB.Contains(searchTerm));
        }

        var employees = await employeeQuery.ToListAsync();
        var selectedSort = sort?.ToLowerInvariant() switch
        {
            "vacation" => "vacation",
            "overtime" => "overtime",
            _ => "name"
        };
        employees = selectedSort switch
        {
            "vacation" => employees
                .OrderBy(employee => employee.CalculateRemainingVacationDays())
                .ThenBy(employee => employee.LastName)
                .ThenBy(employee => employee.FirstName)
                .ToList(),
            "overtime" => employees
                .OrderByDescending(employee => employee.CalculateTotalOvertimeHours())
                .ThenBy(employee => employee.LastName)
                .ThenBy(employee => employee.FirstName)
                .ToList(),
            _ => employees
                .OrderBy(employee => employee.LastName)
                .ThenBy(employee => employee.FirstName)
                .ToList()
        };

        ViewData["Search"] = search;
        ViewData["DepartmentId"] = manager.DepartmentId;
        ViewData["Sort"] = selectedSort;
        ViewData["Departments"] = departments;
        ViewData["ManagerUserIds"] = (await userManager.GetUsersInRoleAsync("Manager"))
            .Select(user => user.Id)
            .ToHashSet();

        return View(employees);
    }

    [HttpGet]
    [Authorize(Roles = "Manager")]
    public async Task<IActionResult> Create()
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        await SetDepartmentNameAsync(manager.DepartmentId);
        return View(new CreateEmployeeViewModel());
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateEmployeeViewModel model)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        await SetDepartmentNameAsync(manager.DepartmentId);
        if (!OibValidator.IsValidOib(model.OIB))
        {
            ModelState.AddModelError(nameof(model.OIB), "Enter a valid OIB.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "An account with this email already exists.");
            return View(model);
        }

        if (await context.Employees.AnyAsync(employee => employee.OIB == model.OIB))
        {
            ModelState.AddModelError(nameof(model.OIB), "An employee with this OIB already exists.");
            return View(model);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);

        if (!await roleManager.RoleExistsAsync("Employee"))
        {
            var createRoleResult = await roleManager.CreateAsync(new IdentityRole("Employee"));
            if (!createRoleResult.Succeeded)
            {
                await transaction.RollbackAsync();
                AddIdentityErrors(createRoleResult);
                return View(model);
            }
        }

        var user = new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = false
        };
        var createUserResult = await userManager.CreateAsync(user);
        if (!createUserResult.Succeeded)
        {
            await transaction.RollbackAsync();
            AddIdentityErrors(createUserResult);
            return View(model);
        }

        var addRoleResult = await userManager.AddToRoleAsync(user, "Employee");
        if (!addRoleResult.Succeeded)
        {
            await transaction.RollbackAsync();
            AddIdentityErrors(addRoleResult);
            return View(model);
        }

        context.Employees.Add(new Employee
        {
            UserId = user.Id,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            OIB = model.OIB,
            DepartmentId = manager.DepartmentId,
            TotalVacationDays = model.TotalVacationDays
        });

        await context.SaveChangesAsync();

        var confirmationToken = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var setupUrl =
            $"/Identity/Account/SetPassword?email={Uri.EscapeDataString(email)}&code={Uri.EscapeDataString(confirmationToken)}";

        await transaction.CommitAsync();
        return View("Provisioned", new EmployeeProvisionedViewModel
        {
            Email = email,
            SetupUrl = setupUrl
        });
    }

    [HttpGet]
    [Authorize(Roles = "Manager")]
    public async Task<IActionResult> ExportPayrollCsv()
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var reportDate = DateTime.Today;
        var today = DateOnly.FromDateTime(reportDate);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);

        var employees = await context.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == manager.DepartmentId)
            .AsSplitQuery()
            .Include(employee => employee.Department)
            .Include(employee => employee.WorkLogs
                .Where(workLog =>
                    workLog.Date >= monthStart &&
                    workLog.Date < nextMonthStart))
            .Include(employee => employee.LeaveRequests
                .Where(request => request.Status == LeaveStatus.Approved))
                .ThenInclude(request => request.LeaveType)
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .ToListAsync();

        var managerUserIds = (await userManager.GetUsersInRoleAsync("Manager"))
            .Select(user => user.Id)
            .ToHashSet();

        var csv = new StringBuilder();
        csv.AppendLine("OIB,FirstName,LastName,Department,Role,TotalWorkedHours,RegularHours,OvertimeHours,TotalVacationDays,RemainingVacationDays");

        foreach (var employee in employees)
        {
            var overtimeHours = employee.CalculateTotalOvertimeHours(
                monthStart,
                nextMonthStart.AddDays(-1));
            var fields = new[]
            {
                employee.OIB,
                employee.FirstName,
                employee.LastName,
                employee.Department.Name,
                managerUserIds.Contains(employee.UserId) ? "Manager" : "Employee",
                employee.CalculateTotalWorkedHours().ToString("0.##", CultureInfo.InvariantCulture),
                (employee.CalculateTotalWorkedHours() - overtimeHours)
                    .ToString("0.##", CultureInfo.InvariantCulture),
                overtimeHours.ToString("0.##", CultureInfo.InvariantCulture),
                employee.TotalVacationDays.ToString(CultureInfo.InvariantCulture),
                employee.CalculateRemainingVacationDays(reportDate.Year)
                    .ToString(CultureInfo.InvariantCulture)
            };
            csv.AppendLine(string.Join(",", fields.Select(EscapeCsvField)));
        }

        var content = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv.ToString()))
            .ToArray();
        var fileName = $"WorkPulse_Payroll_{reportDate:yyyy_MM}.csv";

        return File(content, "text/csv", fileName);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var profile = await GetAuthorizedProfileAsync(id);
        if (profile.Result is not null)
        {
            return profile.Result;
        }

        var accessProfile = profile.AccessProfile!;
        var isManager = User.IsInRole("Manager");
        var employee = await context.Employees
            .AsNoTracking()
            .Where(item =>
                item.Id == id &&
                (isManager
                    ? item.DepartmentId == accessProfile.DepartmentId
                    : item.UserId == accessProfile.UserId))
            .Include(item => item.Department)
            .Include(item => item.WorkLogs)
            .Include(item => item.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(item => item.Id == id);
        if (employee is null)
        {
            return NotFound();
        }

        ViewData["CurrentUserId"] = profile.AccessProfile!.UserId;
        var employeeUser = await userManager.FindByIdAsync(employee.UserId);
        ViewData["IsManager"] = employeeUser is not null &&
            await userManager.IsInRoleAsync(employeeUser, "Manager");

        var reviewerIds = employee.LeaveRequests
            .Where(request => !string.IsNullOrEmpty(request.ReviewedByUserId))
            .Select(request => request.ReviewedByUserId!)
            .Distinct()
            .ToList();
        ViewData["ReviewerNames"] = await userManager.Users
            .Where(identityUser => reviewerIds.Contains(identityUser.Id))
            .Select(identityUser => new
            {
                identityUser.Id,
                identityUser.Email,
                identityUser.UserName
            })
            .ToDictionaryAsync(
                identityUser => identityUser.Id,
                identityUser => identityUser.Email ?? identityUser.UserName ?? "Unknown manager");

        return View(employee);
    }

    [HttpGet]
    public async Task<IActionResult> Timesheet(int id, int? year, int? month)
    {
        var profile = await GetAuthorizedProfileAsync(id);
        if (profile.Result is not null)
        {
            return profile.Result;
        }

        var today = DateTime.Today;
        var selectedYear = year is >= 1 and <= 9999 ? year.Value : today.Year;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : today.Month;
        var monthStart = new DateOnly(selectedYear, selectedMonth, 1);
        var monthEnd = monthStart.AddDays(DateTime.DaysInMonth(selectedYear, selectedMonth) - 1);

        var accessProfile = profile.AccessProfile!;
        var isManager = User.IsInRole("Manager");
        var employee = await context.Employees
            .AsNoTracking()
            .Where(item =>
                item.Id == id &&
                (isManager
                    ? item.DepartmentId == accessProfile.DepartmentId
                    : item.UserId == accessProfile.UserId))
            .AsSplitQuery()
            .Include(item => item.Department)
            .Include(item => item.WorkLogs
                .Where(workLog => workLog.Date >= monthStart && workLog.Date <= monthEnd))
            .Include(item => item.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(item => item.Id == id);
        if (employee is null)
        {
            return NotFound();
        }

        var employeeUser = await userManager.FindByIdAsync(employee.UserId);
        if (employeeUser is null)
        {
            return NotFound();
        }

        var roles = await userManager.GetRolesAsync(employeeUser);
        var workLogHourBreakdowns = employee.CalculateWorkLogHourBreakdowns();
        var yearStart = new DateOnly(selectedYear, 1, 1);
        var yearEnd = selectedYear == 9999
            ? DateOnly.MaxValue
            : new DateOnly(selectedYear, 12, 31);
        var viewModel = new TimesheetViewModel
        {
            EmployeeFullName = $"{employee.FirstName} {employee.LastName}",
            OIB = employee.OIB,
            DepartmentName = employee.Department.Name,
            Role = roles.Contains("Manager") ? "Manager" : "Employee",
            Year = selectedYear,
            Month = selectedMonth,
            ReportingPeriod = monthStart.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy"),
            RemainingVacationDays = employee.CalculateRemainingVacationDays(selectedYear),
            AnnualVacationEntitlement = employee.CalculateAnnualVacationEntitlement(selectedYear),
            UsedVacationDays = employee.CalculateUsedVacationDays(selectedYear),
            WorkLogs = employee.WorkLogs
                .OrderBy(workLog => workLog.Date)
                .ThenBy(workLog => workLog.StartTime)
                .Select(workLog => new TimesheetWorkLogViewModel
                {
                    Date = workLog.Date,
                    CheckIn = workLog.StartTime,
                    CheckOut = workLog.EndTime,
                    BreakDurationMinutes = workLog.BreakDurationMinutes,
                    RegularHours = workLogHourBreakdowns[workLog].RegularHours,
                    OvertimeHours = workLogHourBreakdowns[workLog].OvertimeHours,
                    Note = workLog.Note
                })
                .ToList(),
            ApprovedLeaveRequests = employee.LeaveRequests
                .Where(request =>
                    request.Status == LeaveStatus.Approved &&
                    request.StartDate <= monthEnd &&
                    request.EndDate >= monthStart)
                .OrderBy(request => request.StartDate)
                .Select(request => new TimesheetLeaveRequestViewModel
                {
                    LeaveTypeName = request.LeaveType.Name,
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    WorkingDaysCount = LeaveRequest.CalculateWorkingDays(
                        request.StartDate < yearStart ? yearStart : request.StartDate,
                        request.EndDate > yearEnd ? yearEnd : request.EndDate)
                })
                .ToList()
        };

        return View(viewModel);
    }

    private async Task<(EmployeeAccessProfile? AccessProfile, IActionResult? Result)> GetAuthorizedProfileAsync(
        int employeeId)
    {
        if (User.IsInRole("Manager"))
        {
            var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
            if (manager is null)
            {
                return (null, Forbid());
            }

            var inDepartment = await context.Employees
                .AsNoTracking()
                .AnyAsync(employee =>
                    employee.Id == employeeId &&
                    employee.DepartmentId == manager.DepartmentId);
            return inDepartment
                ? (manager, null)
                : (manager, NotFound());
        }

        var employee = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (employee is null)
        {
            return (null, NotFound());
        }

        return employee.EmployeeId == employeeId
            ? (employee, null)
            : (employee, Forbid());
    }

    private async Task SetDepartmentNameAsync(int departmentId)
    {
        ViewData["DepartmentName"] = await context.Departments
            .AsNoTracking()
            .Where(department => department.Id == departmentId)
            .Select(department => department.Name)
            .SingleOrDefaultAsync();
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }

    private static string EscapeCsvField(string value)
    {
        if (!value.Contains(',') &&
            !value.Contains('"') &&
            !value.Contains('\r') &&
            !value.Contains('\n'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
