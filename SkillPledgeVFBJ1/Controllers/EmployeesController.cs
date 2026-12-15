using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public class EmployeesController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    IEmployeeService employeeService,
    IPayrollCsvExportService payrollCsvExportService,
    ILogger<EmployeesController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        int? departmentId,
        string sort = "name",
        int page = 1)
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

        var directory = await employeeService.GetDirectoryAsync(
            manager.DepartmentId,
            search,
            sort,
            page);

        ViewData["Search"] = search;
        ViewData["DepartmentId"] = manager.DepartmentId;
        ViewData["Sort"] = directory.Sort;
        ViewData["Departments"] = departments;

        return View(directory);
    }

    [HttpGet]
    [Authorize(Roles = "Manager")]
    public async Task<IActionResult> WorkingHours(int? year = null, int? month = null)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var selectedYear = year is >= 1 and <= 9998 ? year.Value : today.Year;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : today.Month;
        var monthStart = new DateOnly(selectedYear, selectedMonth, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        var departmentName = await context.Departments
            .AsNoTracking()
            .Where(department => department.Id == manager.DepartmentId)
            .Select(department => department.Name)
            .SingleOrDefaultAsync();
        if (departmentName is null)
        {
            return NotFound();
        }

        var logs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.Employee.DepartmentId == manager.DepartmentId &&
                workLog.Date >= monthStart &&
                workLog.Date < nextMonthStart)
            .OrderBy(workLog => workLog.Date)
            .ThenBy(workLog => workLog.StartTime)
            .Select(workLog => new
            {
                workLog.Id,
                workLog.EmployeeId,
                workLog.Employee.FirstName,
                workLog.Employee.LastName,
                workLog.Date,
                workLog.StartTime,
                workLog.EndTime,
                workLog.BreakDurationMinutes
            })
            .ToListAsync();

        var rows = logs
            .GroupBy(log => log.EmployeeId)
            .SelectMany(group =>
            {
                var employeeWorkLogs = group.Select(log => new WorkLog
                {
                    Id = log.Id,
                    EmployeeId = log.EmployeeId,
                    Date = log.Date,
                    StartTime = log.StartTime,
                    EndTime = log.EndTime,
                    BreakDurationMinutes = log.BreakDurationMinutes
                }).ToList();
                var employee = new Employee { WorkLogs = employeeWorkLogs };
                var breakdowns = employee.CalculateWorkLogHourBreakdowns();
                var employeeName = $"{group.First().FirstName} {group.First().LastName}";
                return employeeWorkLogs.Select(log => new DepartmentWorkingHoursRowViewModel
                {
                    EmployeeId = log.EmployeeId,
                    EmployeeName = employeeName,
                    Date = log.Date,
                    StartTime = log.StartTime,
                    EndTime = log.EndTime,
                    BreakDurationMinutes = log.BreakDurationMinutes,
                    RegularHours = breakdowns[log].RegularHours,
                    OvertimeHours = breakdowns[log].OvertimeHours
                });
            })
            .OrderBy(row => row.Date)
            .ThenBy(row => row.StartTime)
            .ThenBy(row => row.EmployeeName)
            .ToList();

        return View(new DepartmentWorkingHoursViewModel
        {
            DepartmentName = departmentName,
            Year = selectedYear,
            Month = selectedMonth,
            ReportingPeriod = monthStart.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy"),
            TotalRegularHours = rows.Sum(row => row.RegularHours),
            TotalOvertimeHours = rows.Sum(row => row.OvertimeHours),
            WorkLogs = rows
        });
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

        await PopulateDepartmentOptionsAsync(manager.DepartmentId);
        return View(new CreateEmployeeViewModel
        {
            DepartmentId = manager.DepartmentId
        });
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

        model.OIB = model.OIB?.Trim() ?? string.Empty;
        await PopulateDepartmentOptionsAsync(model.DepartmentId);
        if (!await context.Departments
                .AsNoTracking()
                .AnyAsync(department => department.Id == model.DepartmentId))
        {
            ModelState.AddModelError(nameof(model.DepartmentId), "Select an existing department.");
        }

        if (!OibValidator.IsValidOib(model.OIB) &&
            ModelState.GetFieldValidationState(nameof(model.OIB)) != ModelValidationState.Invalid)
        {
            ModelState.AddModelError(
                nameof(model.OIB),
                "OIB must contain exactly 11 digits.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await employeeService.ProvisionAsync(model, model.DepartmentId);
        if (result.Status == EmployeeProvisioningStatus.EmailAlreadyExists)
        {
            ModelState.AddModelError(nameof(model.Email), "An account with this email already exists.");
        }
        else if (result.Status == EmployeeProvisioningStatus.OibAlreadyExists)
        {
            ModelState.AddModelError(nameof(model.OIB), "An employee with this OIB already exists.");
        }
        else if (result.Status == EmployeeProvisioningStatus.IdentityOperationFailed)
        {
            foreach (var error in result.Errors ?? [])
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }
        else if (result.ProvisionedEmployee is not null)
        {
            return View("Provisioned", result.ProvisionedEmployee);
        }

        return View(model);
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

        try
        {
            var export = await payrollCsvExportService.CreateDepartmentExportAsync(
                manager.DepartmentId,
                HttpContext.RequestAborted);
            return File(
                export.Content,
                "text/csv; charset=utf-8",
                export.FileName);
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException ||
            !HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(
                exception,
                "Could not export payroll for department {DepartmentId}.",
                manager.DepartmentId);
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Payroll export failed",
                detail: "The payroll file could not be generated. Please try again.");
        }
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
            .AsSplitQuery()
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
        var yearStart = new DateOnly(selectedYear, 1, 1);
        var yearEnd = selectedYear == 9999
            ? DateOnly.MaxValue
            : new DateOnly(selectedYear, 12, 31);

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
            .Include(item => item.LeaveRequests
                .Where(request =>
                    request.Status == LeaveStatus.Approved &&
                    ((request.LeaveType.DeductsFromVacation &&
                      request.StartDate <= yearEnd &&
                      request.EndDate >= yearStart) ||
                     (request.StartDate <= monthEnd &&
                      request.EndDate >= monthStart))))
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

    private async Task PopulateDepartmentOptionsAsync(int selectedDepartmentId)
    {
        var departments = await context.Departments
            .AsNoTracking()
            .OrderBy(department => department.Name)
            .Select(department => new { department.Id, department.Name })
            .ToListAsync();
        ViewData["Departments"] = departments
            .Select(department => new SelectListItem(
                department.Name,
                department.Id.ToString(),
                department.Id == selectedDepartmentId))
            .ToList();
    }

}
