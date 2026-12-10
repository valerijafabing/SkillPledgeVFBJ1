using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize]
public class LeaveRequestsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var requests = context.LeaveRequests
            .AsNoTracking()
            .Include(request => request.Employee)
            .Include(request => request.LeaveType)
            .AsQueryable();

        if (!User.IsInRole("Manager"))
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null)
            {
                return Challenge();
            }

            requests = requests.Where(request => request.Employee.UserId == user.Id);
        }

        return View(await requests
            .OrderByDescending(request => request.CreatedAt)
            .ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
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

        var startDate = model.StartDate!.Value;
        var endDate = model.EndDate!.Value;
        var workingDaysCount = LeaveRequest.CalculateWorkingDays(startDate, endDate);
        if (workingDaysCount == 0)
        {
            ModelState.AddModelError(
                nameof(model.EndDate),
                "Selected dates contain no working days (weekend only)");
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

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var employee = await context.Employees
            .AsNoTracking()
            .Include(item => item.LeaveRequests)
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(item => item.UserId == user.Id);
        if (employee is null)
        {
            return NotFound();
        }

        if (employee.HasPersonalLeaveOverlap(startDate, endDate))
        {
            ModelState.AddModelError(
                string.Empty,
                "You already have a pending or approved leave request for these dates");
        }
        else if (await HasDepartmentOverlapAsync(employee.DepartmentId, startDate, endDate))
        {
            ModelState.AddModelError(
                string.Empty,
                "Someone in your department already has overlapping pending or approved leave.");
        }

        if (leaveType.DeductsFromVacation &&
            workingDaysCount > employee.CalculateRemainingVacationDays())
        {
            ModelState.AddModelError(string.Empty, "Insufficient remaining annual leave days.");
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
            ReviewedByUserId = requiresApproval ? null : user.Id
        });

        await context.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        if (!User.IsInRole("Manager"))
        {
            return Forbid();
        }

        var request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.Employee)
                .ThenInclude(employee => employee.Department)
            .Include(leaveRequest => leaveRequest.Employee)
                .ThenInclude(employee => employee.LeaveRequests)
                    .ThenInclude(existingRequest => existingRequest.LeaveType)
            .Include(leaveRequest => leaveRequest.LeaveType)
            .SingleOrDefaultAsync(leaveRequest => leaveRequest.Id == id);
        if (request is null)
        {
            return NotFound();
        }

        if (request.Status != LeaveStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending leave requests can be approved.";
            return RedirectToAction(nameof(Index));
        }

        var hasApprovedDepartmentConflict = await context.LeaveRequests
            .AsNoTracking()
            .AnyAsync(otherRequest =>
                otherRequest.Id != request.Id &&
                otherRequest.EmployeeId != request.EmployeeId &&
                otherRequest.Employee.DepartmentId == request.Employee.DepartmentId &&
                otherRequest.Status == LeaveStatus.Approved &&
                request.StartDate <= otherRequest.EndDate &&
                request.EndDate >= otherRequest.StartDate);
        if (hasApprovedDepartmentConflict)
        {
            TempData["ErrorMessage"] =
                "Department conflict: another employee in this department is already on approved leave";
            return RedirectToAction(nameof(Index));
        }

        if (request.LeaveType.DeductsFromVacation &&
            request.WorkingDaysCount > request.Employee.CalculateRemainingVacationDays())
        {
            TempData["ErrorMessage"] = "Insufficient remaining annual leave days.";
            return RedirectToAction(nameof(Index));
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        request.Status = LeaveStatus.Approved;
        request.ReviewedByUserId = user.Id;

        await context.SaveChangesAsync();
        TempData["StatusMessage"] = "Leave request approved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id)
    {
        if (!User.IsInRole("Manager"))
        {
            return Forbid();
        }

        var request = await context.LeaveRequests
            .SingleOrDefaultAsync(leaveRequest => leaveRequest.Id == id);
        if (request is null)
        {
            return NotFound();
        }

        if (request.Status != LeaveStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending leave requests can be rejected.";
            return RedirectToAction(nameof(Index));
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        request.Status = LeaveStatus.Rejected;
        request.ReviewedByUserId = user.Id;

        await context.SaveChangesAsync();
        TempData["StatusMessage"] = "Leave request rejected.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(int id, string? returnUrl = null)
    {
        var request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.Employee)
            .SingleOrDefaultAsync(leaveRequest => leaveRequest.Id == id);
        if (request is null)
        {
            return NotFound();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (request.Employee.UserId != user.Id)
        {
            return Forbid();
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
        DateOnly endDate)
    {
        var department = await context.Departments
            .AsNoTracking()
            .Include(item => item.Employees)
                .ThenInclude(employee => employee.LeaveRequests)
            .SingleAsync(item => item.Id == departmentId);

        return department.HasOverlappingLeave(startDate, endDate);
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
