using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager")]
public class EmployeesController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    public async Task<IActionResult> Index(string? search, int? departmentId, string sort = "name")
    {
        var departments = await context.Departments
            .AsNoTracking()
            .OrderBy(department => department.Name)
            .ToListAsync();

        IQueryable<SkillPledgeVFBJ1.Models.Employee> employeeQuery = context.Employees
            .AsNoTracking()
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

        if (departmentId.HasValue)
        {
            employeeQuery = employeeQuery.Where(employee => employee.DepartmentId == departmentId.Value);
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
        ViewData["DepartmentId"] = departmentId;
        ViewData["Sort"] = selectedSort;
        ViewData["Departments"] = departments;

        return View(employees);
    }

    [HttpGet]
    public async Task<IActionResult> ExportPayrollCsv()
    {
        var reportDate = DateTime.Today;
        var today = DateOnly.FromDateTime(reportDate);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);

        var employees = await context.Employees
            .AsNoTracking()
            .AsSplitQuery()
            .Include(employee => employee.Department)
            .Include(employee => employee.WorkLogs
                .Where(workLog =>
                    workLog.Date >= monthStart &&
                    workLog.Date < nextMonthStart))
            .Include(employee => employee.LeaveRequests
                .Where(request => request.Status == SkillPledgeVFBJ1.Models.LeaveStatus.Approved))
                .ThenInclude(request => request.LeaveType)
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .ToListAsync();

        var csv = new StringBuilder();
        csv.AppendLine("OIB,FirstName,LastName,Department,Role,TotalWorkedHours,RegularHours,OvertimeHours,TotalVacationDays,RemainingVacationDays");

        foreach (var employee in employees)
        {
            var fields = new[]
            {
                employee.OIB,
                employee.FirstName,
                employee.LastName,
                employee.Department.Name,
                employee.IsManager ? "Manager" : "Employee",
                employee.CalculateTotalWorkedHours().ToString("0.##", CultureInfo.InvariantCulture),
                (employee.CalculateTotalWorkedHours() - employee.CalculateTotalOvertimeHours(
                    monthStart,
                    nextMonthStart.AddDays(-1))).ToString("0.##", CultureInfo.InvariantCulture),
                employee.CalculateTotalOvertimeHours(monthStart, nextMonthStart.AddDays(-1))
                    .ToString("0.##", CultureInfo.InvariantCulture),
                employee.TotalVacationDays.ToString(CultureInfo.InvariantCulture),
                employee.CalculateRemainingVacationDays(reportDate.Year).ToString(CultureInfo.InvariantCulture)
            };
            csv.AppendLine(string.Join(",", fields.Select(EscapeCsvField)));
        }

        var content = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv.ToString()))
            .ToArray();
        var fileName = $"WorkPulse_Payroll_{reportDate:yyyy_MM}.csv";

        return File(content, "text/csv", fileName);
    }

    public async Task<IActionResult> Details(int id)
    {
        var employee = await context.Employees
            .AsNoTracking()
            .Include(profile => profile.Department)
            .Include(profile => profile.WorkLogs)
            .Include(profile => profile.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(profile => profile.Id == id);

        if (employee is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        ViewData["CurrentUserId"] = user?.Id;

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
        var today = DateTime.Today;
        var selectedYear = year is >= 1 and <= 9999 ? year.Value : today.Year;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : today.Month;
        var monthStart = new DateOnly(selectedYear, selectedMonth, 1);
        var monthEnd = monthStart.AddDays(DateTime.DaysInMonth(selectedYear, selectedMonth) - 1);

        var employee = await context.Employees
            .AsNoTracking()
            .AsSplitQuery()
            .Include(profile => profile.Department)
            .Include(profile => profile.WorkLogs
                .Where(workLog => workLog.Date >= monthStart && workLog.Date <= monthEnd))
            .Include(profile => profile.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(profile => profile.Id == id);

        if (employee is null)
        {
            return NotFound();
        }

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
            Role = employee.IsManager ? "Manager" : "Employee",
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
