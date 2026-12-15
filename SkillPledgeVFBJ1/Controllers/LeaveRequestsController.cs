using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize]
[Authorize(Roles = "Manager,Employee")]
public class LeaveRequestsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    ILeaveRequestService leaveRequestService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return User.IsInRole("Manager") ? Forbid() : NotFound();
        }

        var requestList = await leaveRequestService.GetRequestsAsync(
            profile.EmployeeId,
            profile.DepartmentId,
            User.IsInRole("Manager"),
            page);
        var reviewerIds = requestList.Requests
            .Where(request => !string.IsNullOrEmpty(request.ReviewedByUserId))
            .Select(request => request.ReviewedByUserId!)
            .Distinct()
            .ToList();
        ViewData["ReviewerNames"] = await userManager.Users
            .Where(identityUser => reviewerIds.Contains(identityUser.Id))
            .Select(identityUser => new
            {
                identityUser.Id,
                identityUser.Email,
                identityUser.UserName
            })
            .ToDictionaryAsync(
                identityUser => identityUser.Id,
                identityUser => identityUser.Email ?? identityUser.UserName ?? "Unknown manager");

        return View(requestList);
    }

    [HttpGet]
    [Authorize(Roles = "Manager")]
    public async Task<IActionResult> LeaveCalendar(
        int? year,
        int? month,
        int? departmentId,
        string view = "month",
        DateOnly? selectedDate = null,
        int? leaveTypeId = null)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        if (departmentId.HasValue && departmentId.Value != manager.DepartmentId)
        {
            return NotFound();
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var selectedYear = selectedDate?.Year ??
            (year is >= 1 and <= 9999 ? year.Value : today.Year);
        var selectedMonth = selectedDate?.Month ??
            (month is >= 1 and <= 12 ? month.Value : today.Month);
        var requestedView = view.ToLowerInvariant();
        var viewMode = requestedView is "week" or "list" ? requestedView : "month";
        var anchorDate = selectedDate ??
            (year is >= 1 and <= 9999 && month is >= 1 and <= 12
                ? new DateOnly(selectedYear, selectedMonth, 1)
                : today);
        var monthStart = new DateOnly(selectedYear, selectedMonth, 1);
        var monthEnd = selectedYear == 9999 && selectedMonth == 12
            ? DateOnly.MaxValue
            : monthStart.AddMonths(1).AddDays(-1);
        var weekOffset = ((int)anchorDate.DayOfWeek + 6) % 7;
        var weekStartDayNumber = Math.Max(
            DateOnly.MinValue.DayNumber,
            anchorDate.DayNumber - weekOffset);
        var weekStart = DateOnly.FromDayNumber(weekStartDayNumber);
        var weekEnd = weekStart.DayNumber + 6 > DateOnly.MaxValue.DayNumber
            ? DateOnly.MaxValue
            : weekStart.AddDays(6);
        var periodStart = viewMode == "week" ? weekStart : monthStart;
        var periodEnd = viewMode == "week" ? weekEnd : monthEnd;

        var departments = await context.Departments
            .AsNoTracking()
            .Where(department => department.Id == manager.DepartmentId)
            .OrderBy(department => department.Name)
            .Select(department => new LeaveCalendarDepartmentViewModel
            {
                Id = department.Id,
                Name = department.Name
            })
            .ToListAsync();
        var selectedDepartmentId = manager.DepartmentId;
        var employeeQuery = context.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == manager.DepartmentId);

        var employees = await employeeQuery
            .OrderBy(employee => employee.Department.Name)
            .ThenBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .Select(employee => new
            {
                employee.Id,
                employee.DepartmentId,
                DepartmentName = employee.Department.Name,
                employee.FirstName,
                employee.LastName
            })
            .ToListAsync();

        var leaveQuery = context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                (request.Status == LeaveStatus.Approved ||
                 request.Status == LeaveStatus.Pending) &&
                request.StartDate <= periodEnd &&
                request.EndDate >= periodStart);
        leaveQuery = leaveQuery.Where(
            request => request.Employee.DepartmentId == manager.DepartmentId);

        var periodRequests = await leaveQuery
            .Select(request => new LeaveCalendarRequestViewModel
            {
                EmployeeId = request.EmployeeId,
                DepartmentId = request.Employee.DepartmentId,
                DepartmentName = request.Employee.Department.Name,
                EmployeeName = request.Employee.FirstName + " " + request.Employee.LastName,
                EmployeeFirstName = request.Employee.FirstName,
                EmployeeLastName = request.Employee.LastName,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                LeaveTypeId = request.LeaveTypeId,
                LeaveTypeName = request.LeaveType.Name,
                Status = request.Status
            })
            .ToListAsync();

        var leaveRequests = leaveTypeId.HasValue
            ? periodRequests.Where(request => request.LeaveTypeId == leaveTypeId.Value).ToList()
            : periodRequests;

        var leaveTypes = await context.LeaveTypes
            .AsNoTracking()
            .OrderBy(type => type.Name)
            .Select(type => new
            {
                type.Id,
                type.Name
            })
            .ToListAsync();

        var dayCount = viewMode == "week"
            ? weekEnd.DayNumber - weekStart.DayNumber + 1
            : DateTime.DaysInMonth(selectedYear, selectedMonth);
        var daysStart = viewMode == "week" ? weekStart : monthStart;
        var days = Enumerable.Range(0, dayCount)
            .Select(offset => daysStart.AddDays(offset))
            .Select(date => new LeaveCalendarDayViewModel
            {
                Date = date,
                IsToday = date == today,
                OverlapDepartments = periodRequests
                    .Where(request =>
                        request.StartDate <= date && request.EndDate >= date)
                    .GroupBy(request => request.DepartmentId)
                    .Where(group => group.Select(request => request.EmployeeId).Distinct().Count() >= 2)
                    .Select(group => group.First().DepartmentName)
                    .OrderBy(name => name)
                    .ToList()
            })
            .ToList();

        foreach (var department in departments)
        {
            department.Employees = employees
                .Where(employee => employee.DepartmentId == department.Id)
                .Select(employee => new LeaveCalendarEmployeeViewModel
                {
                    Id = employee.Id,
                    Name = $"{employee.FirstName} {employee.LastName}",
                    Initials = EmployeeNameFormatter.GetInitials(
                        employee.FirstName,
                        employee.LastName),
                    CellsByDay = days
                        .Select(day => new
                        {
                            Day = day.Date.Day,
                            Requests = leaveRequests
                                .Where(request =>
                                    request.EmployeeId == employee.Id &&
                                    request.StartDate <= day.Date &&
                                    request.EndDate >= day.Date)
                                .ToList()
                        })
                        .Where(day => day.Requests.Count > 0)
                        .ToDictionary(
                            day => day.Day,
                            day => new LeaveCalendarCellViewModel
                            {
                                IsApproved = day.Requests.Any(
                                    request => request.Status == LeaveStatus.Approved),
                                IsPending = day.Requests.Any(
                                    request => request.Status == LeaveStatus.Pending),
                                Tooltip = string.Join(
                                    ", ",
                                    day.Requests
                                        .Select(request => request.LeaveTypeName)
                                        .Distinct()
                                        .OrderBy(name => name))
                            })
                })
                .ToList();
        }

        var monthStartDate = new DateOnly(selectedYear, selectedMonth, 1);
        var hasPreviousMonth = monthStartDate > DateOnly.MinValue;
        var hasNextMonth = selectedYear < 9999 || selectedMonth < 12;
        var previousMonth = hasPreviousMonth ? monthStartDate.AddMonths(-1) : monthStartDate;
        var nextMonth = hasNextMonth ? monthStartDate.AddMonths(1) : monthStartDate;
        var previousDate = weekStart.DayNumber > DateOnly.MinValue.DayNumber + 6
            ? weekStart.AddDays(-7)
            : DateOnly.MinValue;
        var nextDate = weekEnd.DayNumber + 1 > DateOnly.MaxValue.DayNumber - 6
            ? DateOnly.MaxValue
            : weekStart.AddDays(7);
        var hasPreviousPeriod = viewMode == "week"
            ? weekStart.DayNumber >= DateOnly.MinValue.DayNumber + 7
            : hasPreviousMonth;
        var hasNextPeriod = viewMode == "week"
            ? weekStart.DayNumber <= DateOnly.MaxValue.DayNumber - 7
            : hasNextMonth;
        if (viewMode != "week")
        {
            previousDate = previousMonth;
            nextDate = nextMonth;
        }
        var periodLabel = viewMode == "week"
            ? $"{weekStart:MMM d, yyyy} – {weekEnd:MMM d, yyyy}"
            : monthStart.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy");

        return View("Calendar", new LeaveCalendarViewModel
        {
            Year = selectedYear,
            Month = selectedMonth,
            MonthLabel = monthStart.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy"),
            PeriodLabel = periodLabel,
            ViewMode = viewMode,
            SelectedDate = anchorDate,
            Today = today,
            DepartmentId = selectedDepartmentId,
            LeaveTypeId = leaveTypeId,
            Departments = departments,
            Days = days,
            Requests = leaveRequests
                .OrderBy(request => request.StartDate)
                .ThenBy(request => request.EmployeeName)
                .Select(request => new LeaveCalendarRequestViewModel
                {
                    EmployeeId = request.EmployeeId,
                    DepartmentId = request.DepartmentId,
                    DepartmentName = request.DepartmentName,
                    EmployeeName = request.EmployeeName,
                    EmployeeFirstName = request.EmployeeFirstName,
                    EmployeeLastName = request.EmployeeLastName,
                    EmployeeInitials = EmployeeNameFormatter.GetInitials(
                        request.EmployeeFirstName,
                        request.EmployeeLastName),
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    LeaveTypeId = request.LeaveTypeId,
                    LeaveTypeName = request.LeaveTypeName,
                    Status = request.Status,
                    HasDepartmentOverlap = periodRequests.Any(other =>
                        other.EmployeeId != request.EmployeeId &&
                        other.StartDate <= request.EndDate &&
                        other.EndDate >= request.StartDate)
                })
                .ToList(),
            LeaveTypeOptions =
            [
                new SelectListItem(
                    "All leave types",
                    string.Empty,
                    !leaveTypeId.HasValue),
                .. leaveTypes.Select(type => new SelectListItem(
                    type.Name,
                    type.Id.ToString(),
                    type.Id == leaveTypeId))
            ],
            HasPreviousMonth = hasPreviousMonth,
            HasPreviousPeriod = hasPreviousPeriod,
            PreviousYear = previousMonth.Year,
            PreviousMonth = previousMonth.Month,
            HasNextMonth = hasNextMonth,
            HasNextPeriod = hasNextPeriod,
            NextYear = nextMonth.Year,
            NextMonth = nextMonth.Month,
            PreviousDate = previousDate,
            NextDate = nextDate
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User) is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var employeeExists = await context.Employees
            .AsNoTracking()
            .AnyAsync(employee => employee.UserId == user.Id);
        if (!employeeExists)
        {
            return NotFound();
        }

        var model = new LeaveRequestFormViewModel();
        await PopulateLeaveTypesAsync(model);
        return View(model);
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Preview([FromQuery] LeavePlannerPreviewInputViewModel input)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var preview = await leaveRequestService.PreviewAsync(
            profile.EmployeeId,
            input.LeaveTypeId,
            input.StartDate,
            input.EndDate);
        return Json(preview);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeaveRequestFormViewModel model)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            await PopulateLeaveTypesAsync(model);
            return View(model);
        }

        var result = await leaveRequestService.CreateAsync(
            profile.EmployeeId,
            model.LeaveTypeId!.Value,
            model.StartDate!.Value,
            model.EndDate!.Value,
            model.Reason,
            profile.UserId);
        if (result.Status == LeaveRequestOperationStatus.Succeeded)
        {
            TempData["StatusMessage"] = "Leave request submitted.";
            return RedirectToAction(nameof(Index));
        }

        if (result.Status == LeaveRequestOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status == LeaveRequestOperationStatus.DepartmentLockUnavailable)
        {
            TempData["ErrorMessage"] = "Could not safely check department availability. Please try again.";
            return RedirectToAction(nameof(Index));
        }

        var error = result.Status switch
        {
            LeaveRequestOperationStatus.InvalidLeaveType =>
                (nameof(model.LeaveTypeId), "Select a valid leave type."),
            LeaveRequestOperationStatus.InvalidDateRange =>
                (nameof(model.EndDate), "End date cannot be earlier than start date."),
            LeaveRequestOperationStatus.StartDateInPast =>
                (nameof(model.StartDate), "Leave start date cannot be in the past."),
            LeaveRequestOperationStatus.NoWorkingDays =>
                (nameof(model.EndDate), "Selected dates contain no working days (weekend only)."),
            LeaveRequestOperationStatus.PersonalOverlap =>
                (string.Empty, "You already have a pending or approved leave request for these dates."),
            LeaveRequestOperationStatus.DepartmentOverlap =>
                (string.Empty, "Someone in your department already has overlapping pending or approved leave."),
            LeaveRequestOperationStatus.InsufficientVacationBalance =>
                (string.Empty, "Insufficient annual leave balance for one or more calendar years in this request."),
            _ => (string.Empty, "The leave request could not be submitted. Please try again.")
        };
        ModelState.AddModelError(error.Item1, error.Item2);
        await PopulateLeaveTypesAsync(model);
        return View(model);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var result = await leaveRequestService.ApproveAsync(
            id,
            manager.DepartmentId,
            manager.UserId);
        if (result.Status == LeaveRequestOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status == LeaveRequestOperationStatus.SelfReview)
        {
            return Forbid();
        }

        if (result.Status == LeaveRequestOperationStatus.Succeeded)
        {
            TempData["StatusMessage"] = "Leave request approved.";
            return RedirectToAction(nameof(Index));
        }

        TempData["ErrorMessage"] = result.Status switch
        {
            LeaveRequestOperationStatus.DepartmentLockUnavailable =>
                "Could not safely check department availability. Please try again.",
            LeaveRequestOperationStatus.NotPending => "Only pending leave requests can be approved.",
            LeaveRequestOperationStatus.StartDateInPast =>
                "Leave requests starting in the past cannot be approved.",
            LeaveRequestOperationStatus.NoWorkingDays =>
                "Leave requests must include at least one working day.",
            LeaveRequestOperationStatus.PersonalOverlap =>
                "This employee has another overlapping pending or approved leave request.",
            LeaveRequestOperationStatus.DepartmentOverlap =>
                "Department conflict: another employee has overlapping pending or approved leave.",
            LeaveRequestOperationStatus.InsufficientVacationBalance =>
                "Insufficient annual leave balance for one or more calendar years in this request.",
            _ => "The leave request could not be approved. Please try again."
        };
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deny(LeaveReviewViewModel model)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var rejectionReason = model.RejectionReason?.Trim();
        if (!ModelState.IsValid ||
            string.IsNullOrEmpty(rejectionReason) ||
            rejectionReason.Length > 300)
        {
            TempData["ErrorMessage"] = "A rejection reason of 1 to 300 characters is required.";
            return RedirectToAction(nameof(Index));
        }

        var result = await leaveRequestService.RejectAsync(
            model.Id,
            manager.DepartmentId,
            manager.UserId,
            rejectionReason);
        if (result.Status == LeaveRequestOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status == LeaveRequestOperationStatus.SelfReview)
        {
            return Forbid();
        }

        if (result.Status == LeaveRequestOperationStatus.Succeeded)
        {
            TempData["StatusMessage"] = "Leave request denied.";
            return RedirectToAction(nameof(Index));
        }

        TempData["ErrorMessage"] = result.Status switch
        {
            LeaveRequestOperationStatus.DepartmentLockUnavailable =>
                "Could not safely review this request. Please try again.",
            LeaveRequestOperationStatus.NotPending => "Only pending leave requests can be denied.",
            _ => "The leave request could not be denied. Please try again."
        };
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(int id, string? returnUrl = null)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        var result = await leaveRequestService.WithdrawAsync(id, profile.EmployeeId);
        if (result.Status == LeaveRequestOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status == LeaveRequestOperationStatus.NotPending)
        {
            TempData["ErrorMessage"] = "Only pending leave requests can be withdrawn.";
            return RedirectToAction(nameof(Index));
        }

        TempData["StatusMessage"] = "Leave request withdrawn.";
        if (Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl!);
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateLeaveTypesAsync(LeaveRequestFormViewModel model)
    {
        model.LeaveTypes = await context.LeaveTypes
            .AsNoTracking()
            .OrderBy(type => type.Name)
            .Select(type => new SelectListItem(
                type.Name,
                type.Id.ToString(),
                type.Id == model.LeaveTypeId))
            .ToListAsync();
    }

}
