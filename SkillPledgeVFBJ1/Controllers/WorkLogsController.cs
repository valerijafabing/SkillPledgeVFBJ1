using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public class WorkLogsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    IWorkLogService workLogService) : Controller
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

        ViewData["BackUrl"] = Url.Action("Details", "Employees", new { id = log.EmployeeId });
        ViewData["BackLabel"] = "Employee profile";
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

        var result = await workLogService.DeleteLogAsync(id, profile.EmployeeId);
        if (result.Status == WorkLogOperationStatus.NotFound)
        {
            return NotFound();
        }

        TempData["StatusMessage"] = "Work log deleted.";
        return RedirectToAction("Details", "Employees", new { id = result.EmployeeId });
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User) is null)
        {
            return NotFound();
        }

        ViewData["BackUrl"] = Url.Action("Index", "Dashboard");
        ViewData["BackLabel"] = "Dashboard";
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

        ViewData["BackUrl"] = Url.Action("Index", "Employees");
        ViewData["BackLabel"] = "Employees";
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

        var result = await workLogService.UpdateLogAsync(
            model.Id,
            manager.DepartmentId,
            model);
        if (result.Status == WorkLogOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status != WorkLogOperationStatus.Succeeded)
        {
            AddWorkLogOperationError(result.Status);
            var employeeId = await context.WorkLogs
                .AsNoTracking()
                .Where(workLog =>
                    workLog.Id == model.Id &&
                    workLog.Employee.DepartmentId == manager.DepartmentId)
                .Select(workLog => (int?)workLog.EmployeeId)
                .SingleOrDefaultAsync();
            if (!employeeId.HasValue)
            {
                return NotFound();
            }

            ViewData["BackUrl"] = Url.Action("Details", "Employees", new { id = employeeId.Value });
            ViewData["BackLabel"] = "Employee profile";
            return View(model);
        }

        TempData["StatusMessage"] = "Work log updated.";
        return RedirectToAction("Details", "Employees", new { id = result.EmployeeId });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WorkLogFormViewModel model)
    {
        AddTimeRangeValidationError(model);

        if (!ModelState.IsValid)
        {
            ViewData["BackUrl"] = Url.Action("Index", "Dashboard");
            ViewData["BackLabel"] = "Dashboard";
            return View(model);
        }

        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var result = await workLogService.CreateLogAsync(profile.EmployeeId, model);
        if (result.Status == WorkLogOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status != WorkLogOperationStatus.Succeeded)
        {
            AddWorkLogOperationError(result.Status);
            ViewData["BackUrl"] = Url.Action("Index", "Dashboard");
            ViewData["BackLabel"] = "Dashboard";
            return View(model);
        }

        TempData["StatusMessage"] = "Work log recorded.";
        return RedirectToAction("Details", "Employees", new { id = result.EmployeeId });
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

    private void AddWorkLogOperationError(WorkLogOperationStatus status)
    {
        switch (status)
        {
            case WorkLogOperationStatus.InvalidTimeRange:
                ModelState.AddModelError(
                    nameof(WorkLogFormViewModel.EndTime),
                    "End time must be strictly after start time.");
                break;
            case WorkLogOperationStatus.BreakExceedsDuration:
                ModelState.AddModelError(
                    nameof(WorkLogFormViewModel.BreakDurationMinutes),
                    "Break duration cannot exceed the recorded shift duration.");
                break;
            case WorkLogOperationStatus.OverlapsExistingWorkLog:
                ModelState.AddModelError(
                    string.Empty,
                    "This shift overlaps with an existing work log on the selected date.");
                break;
        }
    }
}
