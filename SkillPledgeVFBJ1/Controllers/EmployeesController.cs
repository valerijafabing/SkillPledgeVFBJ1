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
        var departmentOptions = await context.EmployeeProfiles
            .AsNoTracking()
            .Select(profile => profile.Department)
            .Distinct()
            .OrderBy(department => department)
            .ToListAsync();

        var selectedRoleFilters = roleFilter ?? [];
        var selectedDepartments = departmentOptions
            .Where(department => selectedRoleFilters.Contains($"department:{department}"))
            .ToArray();

        IQueryable<SkillPledgeVFBJ1.Models.EmployeeProfile> employeeQuery = context.EmployeeProfiles
            .AsNoTracking()
            .Include(profile => profile.WorkLogs);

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
            employeeQuery = employeeQuery.Where(profile => selectedDepartments.Contains(profile.Department));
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
        var employee = await context.EmployeeProfiles
            .AsNoTracking()
            .Include(profile => profile.WorkLogs)
            .Include(profile => profile.LeaveRequests)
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
