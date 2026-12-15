using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public class DashboardController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    IWorkLogService workLogService,
    IDashboardQueryService dashboardQueryService,
    IDashboardPreferenceService dashboardPreferenceService,
    TimeProvider timeProvider,
    SeasonalThemeAvailability seasonalThemeAvailability) : Controller
{
    private const string ClockMessageKey = "ClockMessage";
    private const string ClockMessageIsErrorKey = "ClockMessageIsError";

    [HttpGet]
    [Authorize(Roles = "Employee")]
    public async Task<IActionResult> Index()
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var model = await dashboardQueryService.GetEmployeeDashboardAsync(profile.EmployeeId);
        if (model is null)
        {
            return NotFound();
        }

        model.WidgetPreferences = (await dashboardPreferenceService.GetPreferencesAsync(
            profile.UserId,
            isManager: false)).Widgets;
        var seasonalThemeAvailable = seasonalThemeAvailability.IsAvailableNow;
        ViewData["SeasonalThemeAvailable"] = seasonalThemeAvailable;
        if (seasonalThemeAvailable)
        {
            model.SeasonalGreeting = new SeasonalGreetingViewModel
            {
                FirstName = model.Employee.FirstName,
                Kicker = $"Your workspace · {model.Employee.DepartmentName}",
                SupportingText = "Here's your December overview.",
                ShowYearSummaryLink = true
            };
        }

        model.ShiftClock.IsVisible = model.IsWidgetVisible("shift");
        model.ShiftClock.SortOrder = model.GetWidgetOrder("shift");
        model.ShiftClock.Message = TempData[ClockMessageKey] as string;
        model.ShiftClock.MessageIsError =
            TempData[ClockMessageIsErrorKey] as bool? ?? false;
        return View(model);
    }

    [HttpGet]
    [Authorize(Roles = "Employee")]
    public async Task<IActionResult> YourYear(int? year)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var currentYear = timeProvider.GetLocalNow().Year;
        var selectedYear = year ?? currentYear;
        if (selectedYear is < 1 || selectedYear > currentYear)
        {
            return BadRequest();
        }

        var model = await dashboardQueryService.GetEmployeeYearSummaryAsync(
            profile.EmployeeId,
            selectedYear);
        return model is null ? NotFound() : View(model);
    }

    [HttpGet]
    [Authorize(Roles = "Employee")]
    public async Task<IActionResult> WorkingHours(int? year, int? month)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        return RedirectToAction(
            "Timesheet",
            "Employees",
            new { id = profile.EmployeeId, year, month });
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

        var result = await workLogService.ClockInAsync(profile.EmployeeId);
        SetClockMessage(
            result == ClockInResult.Started
                ? "Your shift has started."
                : "You are already clocked in.",
            isError: result != ClockInResult.Started);
        return RedirectToDashboard();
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
            return RedirectToDashboard();
        }

        var result = await workLogService.ClockOutAsync(
            profile.EmployeeId,
            model.BreakDurationMinutes);
        var message = result switch
        {
            ClockOutResult.Saved => "Your shift was saved to your work logs.",
            ClockOutResult.SavedWithDurationCap =>
                "Your shift exceeded the 24-hour limit. The first 24 hours were split across the work-log dates and saved; any additional time was not recorded.",
            ClockOutResult.NoActiveShift => "There is no active shift to clock out.",
            ClockOutResult.TooShort =>
                "A shift must be at least one minute long. Your active clock-in has been kept.",
            ClockOutResult.InvalidLocalTimeRange =>
                "This shift cannot be represented as a single local-time work log. Your active clock-in has been kept.",
            ClockOutResult.BreakExceedsDuration =>
                "Break duration cannot exceed the recorded shift duration. Your active clock-in has been kept.",
            ClockOutResult.OverlapsExistingWorkLog =>
                "This shift overlaps with an existing work log. Your active clock-in has been kept.",
            _ => "The shift could not be saved. Please try again; your active clock-in has been kept."
        };
        SetClockMessage(
            message,
            isError: result is not (ClockOutResult.Saved or ClockOutResult.SavedWithDurationCap));
        return RedirectToDashboard();
    }

    private IActionResult RedirectToDashboard() =>
        User.IsInRole("Manager")
            ? RedirectToAction("Index", "Home")
            : RedirectToAction(nameof(Index));

    private void SetClockMessage(string message, bool isError)
    {
        TempData[ClockMessageKey] = message;
        TempData[ClockMessageIsErrorKey] = isError;
    }
}
