using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;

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
        csv.AppendLine("OIB,FirstName,LastName,Department,Role,TotalWorkedHours,OvertimeHours,TotalVacationDays,RemainingVacationDays");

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
                employee.CalculateTotalOvertimeHours().ToString("0.##", CultureInfo.InvariantCulture),
                employee.TotalVacationDays.ToString(CultureInfo.InvariantCulture),
                employee.CalculateRemainingVacationDays().ToString(CultureInfo.InvariantCulture)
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

        return View(employee);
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
