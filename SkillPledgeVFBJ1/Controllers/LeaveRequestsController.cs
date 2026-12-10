using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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
            .Include(request => request.EmployeeProfile)
            .AsQueryable();

        if (!User.IsInRole("Manager"))
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null)
            {
                return Challenge();
            }

            requests = requests.Where(request => request.EmployeeProfile.UserId == user.Id);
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

        var employeeProfileExists = await context.EmployeeProfiles
            .AnyAsync(profile => profile.UserId == user.Id);
        if (!employeeProfileExists)
        {
            return NotFound();
        }

        return View(new LeaveRequestFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeaveRequestFormViewModel model)
    {
        AddDateRangeValidationError(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var startDate = model.StartDate!.Value;
        var endDate = model.EndDate!.Value;
        var workingDaysCount = CountWeekdays(startDate, endDate);
        AddWorkingDaysValidationError(model, workingDaysCount);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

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

        AddLeaveBalanceValidationError(model, workingDaysCount, employeeProfile);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        context.LeaveRequests.Add(new LeaveRequest
        {
            EmployeeProfileId = employeeProfile.Id,
            StartDate = startDate,
            EndDate = endDate,
            WorkingDaysCount = workingDaysCount,
            Status = LeaveStatus.Pending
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
            .Include(leaveRequest => leaveRequest.EmployeeProfile)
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

        if (!HasSufficientRemainingBalance(request.EmployeeProfile, request.WorkingDaysCount))
        {
            TempData["ErrorMessage"] = "Insufficient remaining annual leave days";
            return RedirectToAction(nameof(Index));
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        request.EmployeeProfile.UsedLeaveDays += request.WorkingDaysCount;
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
    public async Task<IActionResult> Withdraw(int id)
    {
        var request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.EmployeeProfile)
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

        if (request.EmployeeProfile.UserId != user.Id)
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
        return RedirectToAction(nameof(Index));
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

    private void AddWorkingDaysValidationError(
        LeaveRequestFormViewModel model,
        int workingDaysCount)
    {
        if (workingDaysCount == 0)
        {
            ModelState.AddModelError(
                nameof(model.EndDate),
                "Selected dates contain no working days (weekend only)");
        }
    }

    private void AddLeaveBalanceValidationError(
        LeaveRequestFormViewModel model,
        int workingDaysCount,
        EmployeeProfile employeeProfile)
    {
        if (!HasSufficientRemainingBalance(employeeProfile, workingDaysCount))
        {
            ModelState.AddModelError(
                string.Empty,
                "Insufficient remaining annual leave days");
        }
    }

    private static bool HasSufficientRemainingBalance(
        EmployeeProfile employeeProfile,
        int workingDaysCount)
    {
        var remainingLeaveDays = employeeProfile.TotalLeaveDays - employeeProfile.UsedLeaveDays;
        return workingDaysCount <= remainingLeaveDays;
    }

    private static int CountWeekdays(DateOnly startDate, DateOnly endDate)
    {
        var totalDays = endDate.DayNumber - startDate.DayNumber + 1;
        var workingDays = totalDays / 7 * 5;

        for (var offset = 0; offset < totalDays % 7; offset++)
        {
            var dayOfWeek = (DayOfWeek)(((int)startDate.DayOfWeek + offset) % 7);
            if (dayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday)
            {
                workingDays++;
            }
        }

        return workingDays;
    }
}
