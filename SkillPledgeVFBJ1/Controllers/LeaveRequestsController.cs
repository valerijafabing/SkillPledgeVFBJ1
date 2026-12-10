using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize]
[Authorize(Roles = "Manager,Employee")]
public class LeaveRequestsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return User.IsInRole("Manager") ? Forbid() : NotFound();
        }

        var requests = context.LeaveRequests
            .AsNoTracking()
            .Include(request => request.Employee)
            .Include(request => request.LeaveType)
            .AsQueryable();

        if (User.IsInRole("Manager"))
        {
            requests = requests.Where(request =>
                request.Employee.DepartmentId == profile.DepartmentId);
        }
        else
        {
            requests = requests.Where(request => request.EmployeeId == profile.EmployeeId);
        }

        var requestList = await requests
            .OrderByDescending(request => request.CreatedAt)
            .ToListAsync();
        var reviewerIds = requestList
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
    public async Task<IActionResult> LeaveCalendar(int? year, int? month, int? departmentId)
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

        var today = DateTime.Today;
        var selectedYear = year is >= 1 and <= 9999 ? year.Value : today.Year;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : today.Month;
        var monthStart = new DateOnly(selectedYear, selectedMonth, 1);
        var monthEnd = selectedYear == 9999 && selectedMonth == 12
            ? DateOnly.MaxValue
            : monthStart.AddMonths(1).AddDays(-1);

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
                request.StartDate <= monthEnd &&
                request.EndDate >= monthStart);
        leaveQuery = leaveQuery.Where(
            request => request.Employee.DepartmentId == manager.DepartmentId);

        var leaveRequests = await leaveQuery
            .Select(request => new LeaveCalendarRequestViewModel
            {
                EmployeeId = request.EmployeeId,
                DepartmentId = request.Employee.DepartmentId,
                DepartmentName = request.Employee.Department.Name,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                LeaveTypeName = request.LeaveType.Name,
                Status = request.Status
            })
            .ToListAsync();

        var days = Enumerable.Range(0, DateTime.DaysInMonth(selectedYear, selectedMonth))
            .Select(offset => monthStart.AddDays(offset))
            .Select(date => new LeaveCalendarDayViewModel
            {
                Date = date,
                OverlapDepartments = leaveRequests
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

        return View("Calendar", new LeaveCalendarViewModel
        {
            Year = selectedYear,
            Month = selectedMonth,
            MonthLabel = monthStart.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy"),
            DepartmentId = selectedDepartmentId,
            Departments = departments,
            Days = days,
            HasPreviousMonth = hasPreviousMonth,
            PreviousYear = previousMonth.Year,
            PreviousMonth = previousMonth.Month,
            HasNextMonth = hasNextMonth,
            NextYear = nextMonth.Year,
            NextMonth = nextMonth.Month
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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeaveRequestFormViewModel model)
    {
        var profile = await EmployeeAccess.GetCurrentProfileAsync(context, userManager, User);
        if (profile is null)
        {
            return NotFound();
        }

        AddDateRangeValidationError(model);
        if (model.StartDate.HasValue &&
            model.StartDate.Value < DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError(
                nameof(model.StartDate),
                "Leave start date cannot be in the past");
        }

        if (!ModelState.IsValid)
        {
            await PopulateLeaveTypesAsync(model);
            return View(model);
        }

        var leaveType = await context.LeaveTypes
            .AsNoTracking()
            .SingleOrDefaultAsync(type => type.Id == model.LeaveTypeId);
        if (leaveType is null)
        {
            ModelState.AddModelError(nameof(model.LeaveTypeId), "Select a valid leave type.");
        }

        if (!ModelState.IsValid || leaveType is null)
        {
            await PopulateLeaveTypesAsync(model);
            return View(model);
        }

        var user = await userManager.FindByIdAsync(profile.UserId);
        if (user is null)
        {
            return Challenge();
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        var employeeDetails = await context.Employees
            .AsNoTracking()
            .Where(item => item.Id == profile.EmployeeId)
            .Select(item => new { item.Id, item.DepartmentId })
            .SingleOrDefaultAsync();
        if (employeeDetails is null)
        {
            return NotFound();
        }

        if (!await AcquireDepartmentApprovalLockAsync(employeeDetails.DepartmentId))
        {
            TempData["ErrorMessage"] = "Could not safely check department availability. Please try again.";
            return RedirectToAction(nameof(Index));
        }

        var employee = await context.Employees
            .AsNoTracking()
            .Include(item => item.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(item => item.Id == employeeDetails.Id);
        if (employee is null)
        {
            return NotFound();
        }

        var startDate = model.StartDate!.Value;
        var endDate = model.EndDate!.Value;
        var workingDaysCount = LeaveRequest.CalculateWorkingDays(startDate, endDate);
        if (workingDaysCount == 0)
        {
            ModelState.AddModelError(
                nameof(model.EndDate),
                "Selected dates contain no working days (weekend only).");
        }

        if (employee.HasPersonalLeaveOverlap(startDate, endDate))
        {
            ModelState.AddModelError(
                string.Empty,
                "You already have a pending or approved leave request for these dates.");
        }
        else if (await HasDepartmentOverlapAsync(employee.DepartmentId, startDate, endDate))
        {
            ModelState.AddModelError(
                string.Empty,
                "Someone in your department already has overlapping pending or approved leave.");
        }

        if (leaveType.DeductsFromVacation &&
            !employee.HasSufficientVacationBalance(startDate, endDate))
        {
            ModelState.AddModelError(
                string.Empty,
                "Insufficient annual leave balance for one or more calendar years in this request.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateLeaveTypesAsync(model);
            return View(model);
        }

        var requiresApproval = leaveType.RequiresApproval;
        context.LeaveRequests.Add(new LeaveRequest
        {
            EmployeeId = employee.Id,
            LeaveTypeId = leaveType.Id,
            StartDate = startDate,
            EndDate = endDate,
            WorkingDaysCount = workingDaysCount,
            Reason = model.Reason,
            Status = requiresApproval ? LeaveStatus.Pending : LeaveStatus.Approved,
            ReviewedByUserId = requiresApproval ? null : user.Id,
            ReviewedAt = requiresApproval ? null : DateTime.UtcNow
        });

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        var requestDetails = await context.LeaveRequests
            .AsNoTracking()
            .Where(leaveRequest =>
                leaveRequest.Id == id &&
                leaveRequest.Employee.DepartmentId == manager.DepartmentId)
            .Select(leaveRequest => new
            {
                leaveRequest.Employee.DepartmentId,
                EmployeeUserId = leaveRequest.Employee.UserId
            })
            .SingleOrDefaultAsync();
        if (requestDetails is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (requestDetails.EmployeeUserId == user.Id)
        {
            return Forbid();
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        if (!await AcquireDepartmentApprovalLockAsync(requestDetails.DepartmentId))
        {
            TempData["ErrorMessage"] = "Could not safely check department availability. Please try again.";
            return RedirectToAction(nameof(Index));
        }

        var request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.Employee)
                .ThenInclude(employee => employee.LeaveRequests)
                    .ThenInclude(existingRequest => existingRequest.LeaveType)
            .Include(leaveRequest => leaveRequest.LeaveType)
            .SingleOrDefaultAsync(leaveRequest =>
                leaveRequest.Id == id &&
                leaveRequest.Employee.DepartmentId == manager.DepartmentId);
        if (request is null)
        {
            return NotFound();
        }

        if (request.Status != LeaveStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending leave requests can be approved.";
            return RedirectToAction(nameof(Index));
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (request.StartDate < today)
        {
            TempData["ErrorMessage"] = "Leave requests starting in the past cannot be approved.";
            return RedirectToAction(nameof(Index));
        }

        var workingDaysCount = LeaveRequest.CalculateWorkingDays(
            request.StartDate,
            request.EndDate);
        if (workingDaysCount == 0)
        {
            TempData["ErrorMessage"] = "Leave requests must include at least one working day.";
            return RedirectToAction(nameof(Index));
        }

        if (request.Employee.HasPersonalLeaveOverlap(
                request.StartDate,
                request.EndDate,
                request.Id))
        {
            TempData["ErrorMessage"] = "This employee has another overlapping pending or approved leave request.";
            return RedirectToAction(nameof(Index));
        }

        if (await HasDepartmentOverlapAsync(
                request.Employee.DepartmentId,
                request.StartDate,
                request.EndDate,
                request.Id))
        {
            TempData["ErrorMessage"] =
                "Department conflict: another employee has overlapping pending or approved leave.";
            return RedirectToAction(nameof(Index));
        }

        if (request.LeaveType.DeductsFromVacation &&
            !request.Employee.HasSufficientVacationBalance(request.StartDate, request.EndDate))
        {
            TempData["ErrorMessage"] =
                "Insufficient annual leave balance for one or more calendar years in this request.";
            return RedirectToAction(nameof(Index));
        }

        request.Status = LeaveStatus.Approved;
        request.ReviewedByUserId = user.Id;
        request.ReviewedAt = DateTime.UtcNow;
        request.WorkingDaysCount = workingDaysCount;

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["StatusMessage"] = "Leave request approved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(LeaveReviewViewModel model)
    {
        var manager = await EmployeeAccess.GetCurrentManagerAsync(context, userManager, User);
        if (manager is null)
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "A rejection reason of 1 to 300 characters is required.";
            return RedirectToAction(nameof(Index));
        }

        var requestDetails = await context.LeaveRequests
            .AsNoTracking()
            .Where(leaveRequest =>
                leaveRequest.Id == model.Id &&
                leaveRequest.Employee.DepartmentId == manager.DepartmentId)
            .Select(leaveRequest => new
            {
                leaveRequest.Employee.DepartmentId,
                EmployeeUserId = leaveRequest.Employee.UserId
            })
            .SingleOrDefaultAsync();
        if (requestDetails is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (requestDetails.EmployeeUserId == user.Id)
        {
            return Forbid();
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        if (!await AcquireDepartmentApprovalLockAsync(requestDetails.DepartmentId))
        {
            TempData["ErrorMessage"] = "Could not safely review this request. Please try again.";
            return RedirectToAction(nameof(Index));
        }

        var request = await context.LeaveRequests
            .SingleOrDefaultAsync(leaveRequest =>
                leaveRequest.Id == model.Id &&
                leaveRequest.Employee.DepartmentId == manager.DepartmentId);
        if (request is null)
        {
            return NotFound();
        }

        if (request.Status != LeaveStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending leave requests can be rejected.";
            return RedirectToAction(nameof(Index));
        }

        request.Status = LeaveStatus.Rejected;
        request.ReviewedByUserId = user.Id;
        request.ReviewedAt = DateTime.UtcNow;
        request.RejectionReason = model.RejectionReason!.Trim();

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["StatusMessage"] = "Leave request rejected.";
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

        var request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.Employee)
            .SingleOrDefaultAsync(leaveRequest =>
                leaveRequest.Id == id &&
                leaveRequest.EmployeeId == profile.EmployeeId);
        if (request is null)
        {
            return NotFound();
        }

        if (request.Status != LeaveStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending leave requests can be withdrawn.";
            return RedirectToAction(nameof(Index));
        }

        context.LeaveRequests.Remove(request);
        await context.SaveChangesAsync();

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

    private async Task<bool> HasDepartmentOverlapAsync(
        int departmentId,
        DateOnly startDate,
        DateOnly endDate,
        int? excludeRequestId = null)
    {
        var department = await context.Departments
            .AsNoTracking()
            .Include(item => item.Employees)
                .ThenInclude(employee => employee.LeaveRequests)
            .SingleAsync(item => item.Id == departmentId);

        return department.HasOverlappingLeave(startDate, endDate, excludeRequestId);
    }

    private async Task<bool> AcquireDepartmentApprovalLockAsync(int departmentId)
    {
        if (!context.Database.IsSqlServer())
        {
            throw new InvalidOperationException(
                "Leave approval serialization requires the configured SQL Server provider.");
        }

        var resourceName = $"WorkPulse.LeaveApproval.Department.{departmentId}";
        var connection = context.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = @resourceName,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;
            SELECT @lockResult;
            """;
        var resourceParameter = command.CreateParameter();
        resourceParameter.ParameterName = "@resourceName";
        resourceParameter.Value = resourceName;
        command.Parameters.Add(resourceParameter);
        var lockResult = Convert.ToInt32(
            await command.ExecuteScalarAsync(),
            CultureInfo.InvariantCulture);

        return lockResult >= 0;
    }

    private void AddDateRangeValidationError(LeaveRequestFormViewModel model)
    {
        if (model.StartDate.HasValue &&
            model.EndDate.HasValue &&
            model.EndDate.Value < model.StartDate.Value)
        {
            ModelState.AddModelError(
                nameof(model.EndDate),
                "End date cannot be earlier than start date");
        }
    }
}
