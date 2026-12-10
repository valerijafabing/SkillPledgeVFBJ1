using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;

namespace SkillPledgeVFBJ1.Controllers;

public class EmployeesController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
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

        if (employee is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        ViewData["CurrentUserId"] = user?.Id;

        return View(employee);
    }
}
