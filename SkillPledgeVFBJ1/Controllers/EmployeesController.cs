using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;

namespace SkillPledgeVFBJ1.Controllers;

public class EmployeesController(ApplicationDbContext context) : Controller
{
    public async Task<IActionResult> Index()
    {
        var employees = await context.EmployeeProfiles
            .AsNoTracking()
            .Include(profile => profile.WorkLogs)
            .OrderBy(profile => profile.LastName)
            .ThenBy(profile => profile.FirstName)
            .ToListAsync();

        return View(employees);
    }

    public async Task<IActionResult> Details(int id)
    {
        var employee = await context.EmployeeProfiles
            .AsNoTracking()
            .Include(profile => profile.WorkLogs)
            .Include(profile => profile.LeaveRequests)
            .SingleOrDefaultAsync(profile => profile.Id == id);

        return employee is null ? NotFound() : View(employee);
    }
}
