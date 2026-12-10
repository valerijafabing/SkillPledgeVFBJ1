using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

public class WorkLogsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var log = await context.WorkLogs
            .Include(workLog => workLog.EmployeeProfile)
            .SingleOrDefaultAsync(workLog => workLog.Id == id);

        if (log is null)
        {
            return NotFound();
        }

        if (!await IsOwner(log))
        {
            return Forbid();
        }

        return View(log);
    }

    [Authorize]
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var log = await context.WorkLogs
            .Include(workLog => workLog.EmployeeProfile)
            .SingleOrDefaultAsync(workLog => workLog.Id == id);

        if (log is null)
        {
            return NotFound();
        }

        if (!await IsOwner(log))
        {
            return Forbid();
        }

        var employeeProfileId = log.EmployeeProfileId;
        context.WorkLogs.Remove(log);
        await context.SaveChangesAsync();

        return RedirectToAction("Details", "Employees", new { id = employeeProfileId });
    }

    [Authorize]
    [HttpGet]
    public IActionResult Create()
    {
        return View(new WorkLogFormViewModel());
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WorkLogFormViewModel model)
    {
        if (model.StartTime.HasValue &&
            model.EndTime.HasValue &&
            model.EndTime.Value <= model.StartTime.Value)
        {
            ModelState.AddModelError(
                nameof(model.EndTime),
                "End time must be strictly after start time");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var date = model.Date!.Value;
        var startTime = model.StartTime!.Value;
        var endTime = model.EndTime!.Value;

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var employeeProfile = await context.EmployeeProfiles
            .SingleOrDefaultAsync(profile => profile.UserId == user.Id);
        if (employeeProfile is null)
        {
            return NotFound();
        }

        var overlapsExistingLog = await context.WorkLogs.AnyAsync(log =>
            log.EmployeeProfileId == employeeProfile.Id &&
            log.Date == date &&
            startTime < log.EndTime &&
            endTime > log.StartTime);
        if (overlapsExistingLog)
        {
            ModelState.AddModelError(
                string.Empty,
                "This shift overlaps with an existing work log on the selected date");
            return View(model);
        }

        context.WorkLogs.Add(new WorkLog
        {
            EmployeeProfileId = employeeProfile.Id,
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            Note = model.Note
        });

        await context.SaveChangesAsync();

        return RedirectToAction("Details", "Employees", new { id = employeeProfile.Id });
    }

    private async Task<bool> IsOwner(WorkLog log)
    {
        var user = await userManager.GetUserAsync(User);
        return user is not null && log.EmployeeProfile.UserId == user.Id;
    }
}
