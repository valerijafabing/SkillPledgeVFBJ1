using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize]
public class DashboardController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var employee = await context.Employees
            .AsNoTracking()
            .AsSplitQuery()
            .Include(item => item.Department)
                .ThenInclude(department => department.Employees)
                    .ThenInclude(departmentEmployee => departmentEmployee.LeaveRequests)
            .Include(item => item.WorkLogs)
            .Include(item => item.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(item => item.UserId == user.Id);
        if (employee is null)
        {
            return NotFound();
        }

        return View(new DashboardViewModel
        {
            Employee = employee,
            WorkLogs = employee.WorkLogs
                .OrderByDescending(workLog => workLog.Date)
                .ThenByDescending(workLog => workLog.StartTime)
                .ToList(),
            LeaveRequests = employee.LeaveRequests
                .OrderByDescending(request => request.StartDate)
                .ToList(),
            RemainingVacationDays = employee.CalculateRemainingVacationDays(),
            TotalWorkedHours = employee.CalculateTotalWorkedHours(),
            TotalOvertimeHours = employee.CalculateTotalOvertimeHours()
        });
    }
}
