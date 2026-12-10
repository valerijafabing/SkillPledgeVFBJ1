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
}
