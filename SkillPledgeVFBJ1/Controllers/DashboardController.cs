using System.Globalization;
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
public class DashboardController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    private const string ClockInSessionKeyPrefix = "WorkPulse.ClockIn.";
    private const string ClockMessageKey = "ClockMessage";
    private const string ClockMessageIsErrorKey = "ClockMessageIsError";

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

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
            .SingleOrDefaultAsync(item => item.Id == profile.EmployeeId);
        if (employee is null)
        {
            return NotFound();
        }

        var clockInStartedAt = ReadClockInStartedAt(user.Id);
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
            RemainingVacationDays = employee.CalculateRemainingVacationDays(DateTime.Today.Year),
            TotalWorkedHours = employee.CalculateTotalWorkedHours(),
            TotalOvertimeHours = employee.CalculateTotalOvertimeHours(),
            ClockInStartedAt = clockInStartedAt,
            ClockInStartedAtUnixMilliseconds = clockInStartedAt.HasValue
                ? new DateTimeOffset(clockInStartedAt.Value).ToUnixTimeMilliseconds()
                : null,
            ClockMessage = TempData[ClockMessageKey] as string,
            ClockMessageIsError = TempData[ClockMessageIsErrorKey] as bool? ?? false
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClockIn()
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (ReadClockInStartedAt(user.Id).HasValue)
        {
            SetClockMessage("You are already clocked in.", isError: true);
            return RedirectToAction(nameof(Index));
        }

        HttpContext.Session.SetString(
            GetClockInSessionKey(user.Id),
            DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
        SetClockMessage("Your shift has started.", isError: false);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClockOut(DashboardClockOutViewModel model)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var startedAt = ReadClockInStartedAt(user.Id);
        if (!startedAt.HasValue)
        {
            if (TempData[ClockMessageKey] is null)
            {
                SetClockMessage("There is no active shift to clock out.", isError: true);
            }

            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            SetClockMessage(
                string.Join(
                    " ",
                    ModelState.Values
                        .SelectMany(value => value.Errors)
                        .Select(error => error.ErrorMessage)
                        .Where(message => !string.IsNullOrWhiteSpace(message))),
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var startedDate = DateOnly.FromDateTime(startedAt.Value);
        if (startedDate != today)
        {
            SetClockMessage(
                "This shift started on a different day. Overnight shifts cannot be saved; the active clock-in has been kept.",
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        var startTime = TimeOnly.FromDateTime(startedAt.Value);
        var endTime = new TimeOnly(now.Hour, now.Minute);
        if (endTime.ToTimeSpan() - startTime.ToTimeSpan() < TimeSpan.FromMinutes(1))
        {
            SetClockMessage(
                "A shift must be at least one minute long. Your active clock-in has been kept.",
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        if (model.BreakDurationMinutes >
            (endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalMinutes)
        {
            SetClockMessage(
                "Break duration cannot exceed the recorded shift duration. Your active clock-in has been kept.",
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        var employee = await context.Employees
            .Include(item => item.WorkLogs)
            .SingleOrDefaultAsync(item => item.Id == profile.EmployeeId);
        if (employee is null)
        {
            return NotFound();
        }

        if (employee.HasShiftOverlap(today, startTime, endTime))
        {
            SetClockMessage(
                "This shift overlaps with an existing work log. Your active clock-in has been kept.",
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        var workLog = new WorkLog
        {
            EmployeeId = employee.Id,
            Employee = employee,
            Date = today,
            StartTime = startTime,
            EndTime = endTime,
            BreakDurationMinutes = model.BreakDurationMinutes
        };
        if (!TryValidateModel(workLog))
        {
            var validationMessage = string.Join(
                " ",
                ModelState.Values
                    .SelectMany(value => value.Errors)
                    .Select(error => error.ErrorMessage)
                    .Where(message => !string.IsNullOrWhiteSpace(message)));
            SetClockMessage(
                string.IsNullOrWhiteSpace(validationMessage)
                    ? "The shift could not be saved because its data is invalid. Your active clock-in has been kept."
                    : $"{validationMessage} Your active clock-in has been kept.",
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        context.WorkLogs.Add(workLog);
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            SetClockMessage(
                "The shift could not be saved. Please try again; your active clock-in has been kept.",
                isError: true);
            return RedirectToAction(nameof(Index));
        }

        HttpContext.Session.Remove(GetClockInSessionKey(user.Id));
        SetClockMessage("Your shift was saved to your work logs.", isError: false);
        return RedirectToAction(nameof(Index));
    }

    private DateTime? ReadClockInStartedAt(string userId)
    {
        var key = GetClockInSessionKey(userId);
        var value = HttpContext.Session.GetString(key);
        if (value is null)
        {
            return null;
        }

        if (DateTime.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var startedAt))
        {
            return startedAt;
        }

        HttpContext.Session.Remove(key);
        SetClockMessage("The saved clock-in state was invalid and has been cleared. Please clock in again.", isError: true);
        return null;
    }

    private void SetClockMessage(string message, bool isError)
    {
        TempData[ClockMessageKey] = message;
        TempData[ClockMessageIsErrorKey] = isError;
    }

    private static string GetClockInSessionKey(string userId)
    {
        return $"{ClockInSessionKeyPrefix}{userId}";
    }
}
