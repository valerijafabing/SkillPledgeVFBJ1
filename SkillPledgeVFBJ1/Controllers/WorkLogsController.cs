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
            .AsNoTracking()
            .Include(workLog => workLog.Employee)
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
            .Include(workLog => workLog.Employee)
            .SingleOrDefaultAsync(workLog => workLog.Id == id);

        if (log is null)
        {
            return NotFound();
        }

        if (!await IsOwner(log))
        {
            return Forbid();
        }

        var employeeId = log.EmployeeId;
        context.WorkLogs.Remove(log);
        await context.SaveChangesAsync();

        return RedirectToAction("Details", "Employees", new { id = employeeId });
    }

    [Authorize]
    [HttpGet]
    public IActionResult Create()
    {
        return View(new WorkLogFormViewModel());
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var log = await context.WorkLogs
            .AsNoTracking()
            .Include(workLog => workLog.Employee)
            .SingleOrDefaultAsync(workLog => workLog.Id == id);

        if (log is null)
        {
            return NotFound();
        }

        if (!await IsOwner(log))
        {
            return Forbid();
        }

        return View(new WorkLogFormViewModel
        {
            Id = log.Id,
            Date = log.Date,
            StartTime = log.StartTime,
            EndTime = log.EndTime,
            Note = log.Note
        });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(WorkLogFormViewModel model)
    {
        var log = await context.WorkLogs
            .Include(workLog => workLog.Employee)
            .SingleOrDefaultAsync(workLog => workLog.Id == model.Id);

        if (log is null)
        {
            return NotFound();
        }

        if (!await IsOwner(log))
        {
            return Forbid();
        }

        AddTimeRangeValidationError(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var date = model.Date!.Value;
        var startTime = model.StartTime!.Value;
        var endTime = model.EndTime!.Value;

        var overlapsExistingLog = await context.WorkLogs
            .AsNoTracking()
            .AnyAsync(workLog =>
            workLog.EmployeeId == log.EmployeeId &&
            workLog.Date == date &&
            workLog.Id != model.Id &&
            startTime < workLog.EndTime &&
            endTime > workLog.StartTime);
        if (overlapsExistingLog)
        {
            ModelState.AddModelError(
                string.Empty,
                "This shift overlaps with an existing work log on the selected date");
            return View(model);
        }

        log.Date = date;
        log.StartTime = startTime;
        log.EndTime = endTime;
        log.Note = model.Note;

        await context.SaveChangesAsync();

        return RedirectToAction("Details", "Employees", new { id = log.EmployeeId });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WorkLogFormViewModel model)
    {
        AddTimeRangeValidationError(model);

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

        var employee = await context.Employees
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == user.Id);
        if (employee is null)
        {
            return NotFound();
        }

        var overlapsExistingLog = await context.WorkLogs
            .AsNoTracking()
            .AnyAsync(log =>
            log.EmployeeId == employee.Id &&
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
            EmployeeId = employee.Id,
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            Note = model.Note
        });

        await context.SaveChangesAsync();

        return RedirectToAction("Details", "Employees", new { id = employee.Id });
    }

    private void AddTimeRangeValidationError(WorkLogFormViewModel model)
    {
        if (model.StartTime.HasValue &&
            model.EndTime.HasValue &&
            model.EndTime.Value <= model.StartTime.Value)
        {
            ModelState.AddModelError(
                nameof(model.EndTime),
                "End time must be strictly after start time");
        }
    }

    private async Task<bool> IsOwner(WorkLog log)
    {
        var user = await userManager.GetUserAsync(User);
        return user is not null && log.Employee.UserId == user.Id;
    }
}
