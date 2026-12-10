using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;

namespace SkillPledgeVFBJ1.Controllers;

public class EmployeesController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    public async Task<IActionResult> Index(string? search, string[]? roleFilter)
    {
        var departmentOptions = await context.Departments
            .AsNoTracking()
            .Select(department => department.Name)
            .OrderBy(department => department)
            .ToListAsync();

        var selectedRoleFilters = roleFilter ?? [];
        var selectedDepartments = departmentOptions
            .Where(department => selectedRoleFilters.Contains($"department:{department}"))
            .ToArray();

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

        var managersOnly = selectedRoleFilters.Contains("manager");
        var employeesOnly = selectedRoleFilters.Contains("employee");
        if (managersOnly != employeesOnly)
        {
            employeeQuery = employeeQuery.Where(profile => profile.IsManager == managersOnly);
        }

        if (selectedDepartments.Length > 0)
        {
            employeeQuery = employeeQuery.Where(employee =>
                selectedDepartments.Contains(employee.Department.Name));
        }

        var employees = await employeeQuery
            .OrderBy(profile => profile.LastName)
            .ThenBy(profile => profile.FirstName)
            .ToListAsync();

        ViewData["Search"] = search;
        ViewData["RoleFilters"] = selectedRoleFilters;
        ViewData["Departments"] = departmentOptions;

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
