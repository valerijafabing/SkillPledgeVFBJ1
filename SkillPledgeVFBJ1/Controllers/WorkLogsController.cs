using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public class WorkLogsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var log = await context.WorkLogs
            .AsNoTracking()
            .Include(workLog => workLog.Employee)
            .SingleOrDefaultAsync(workLog =>
                workLog.Id == id &&
                workLog.EmployeeId == profile.EmployeeId);

        if (log is null)
        {
            return NotFound();
        }

        return View(log);
    }

    [Authorize]
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var log = await context.WorkLogs
            .Include(workLog => workLog.Employee)
            .SingleOrDefaultAsync(workLog =>
                workLog.Id == id &&
                workLog.EmployeeId == profile.EmployeeId);

        if (log is null)
        {
            return NotFound();
        }

        var employeeId = log.EmployeeId;
        context.WorkLogs.Remove(log);
        await context.SaveChangesAsync();

        return RedirectToAction("Details", "Employees", new { id = employeeId });
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User) is null)
        {
            return NotFound();
        }

        return View(new WorkLogFormViewModel());
    }

    [Authorize(Roles = "Manager")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var log = await context.WorkLogs
            .AsNoTracking()
            .Include(workLog => workLog.Employee)
            .SingleOrDefaultAsync(workLog =>
                workLog.Id == id &&
                workLog.Employee.DepartmentId == manager.DepartmentId);

        if (log is null)
        {
            return NotFound();
        }

        return View(new WorkLogFormViewModel
        {
            Id = log.Id,
            Date = log.Date,
            StartTime = log.StartTime,
            EndTime = log.EndTime,
            BreakDurationMinutes = log.BreakDurationMinutes,
            Note = log.Note
        });
    }

    [Authorize(Roles = "Manager")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(WorkLogFormViewModel model)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var log = await context.WorkLogs
            .Include(workLog => workLog.Employee)
                .ThenInclude(employee => employee.WorkLogs)
            .SingleOrDefaultAsync(workLog =>
                workLog.Id == model.Id &&
                workLog.Employee.DepartmentId == manager.DepartmentId);

        if (log is null)
        {
            return NotFound();
        }

        AddTimeRangeValidationError(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var date = model.Date!.Value;
        var startTime = model.StartTime!.Value;
        var endTime = model.EndTime!.Value;

        if (log.Employee.HasShiftOverlap(date, startTime, endTime, model.Id))
        {
            ModelState.AddModelError(
                string.Empty,
                "This shift overlaps with an existing work log on the selected date");
            return View(model);
        }

        log.Date = date;
        log.StartTime = startTime;
        log.EndTime = endTime;
        log.BreakDurationMinutes = model.BreakDurationMinutes;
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

        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var employee = await context.Employees
            .Include(item => item.WorkLogs)
            .SingleOrDefaultAsync(item => item.Id == profile.EmployeeId);
        if (employee is null)
        {
            return NotFound();
        }

        if (employee.HasShiftOverlap(date, startTime, endTime))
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
            BreakDurationMinutes = model.BreakDurationMinutes,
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

        if (model.StartTime.HasValue &&
            model.EndTime.HasValue &&
            model.EndTime.Value > model.StartTime.Value &&
            model.BreakDurationMinutes >
            (model.EndTime.Value - model.StartTime.Value).TotalMinutes)
        {
            ModelState.AddModelError(
                nameof(model.BreakDurationMinutes),
                "Break duration cannot exceed the recorded shift duration.");
        }
    }

}
