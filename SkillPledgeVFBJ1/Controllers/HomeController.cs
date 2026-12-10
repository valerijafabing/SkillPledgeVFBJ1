using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;
using System.Diagnostics;

namespace SkillPledgeVFBJ1.Controllers
{
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;

        public HomeController(
            ApplicationDbContext context,
            UserManager<IdentityUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public async Task<IActionResult> Index()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                return Redirect("/Identity/Account/Login");
            }

            if (User.IsInRole("Manager"))
            {
                var manager = await EmployeeAccess.GetCurrentManagerAsync(
                    _context,
                    _userManager,
                    User);
                if (manager is null)
                {
                    return Forbid();
                }

                var today = DateOnly.FromDateTime(DateTime.Today);
                var monthStart = new DateOnly(today.Year, today.Month, 1);
                var nextMonthStart = monthStart.AddMonths(1);
                var absenceHorizon = today.AddDays(14);

                var departments = await _context.Departments
                    .AsNoTracking()
                    .Where(department => department.Id == manager.DepartmentId)
                    .AsSplitQuery()
                    .Include(department => department.Employees)
                        .ThenInclude(employee => employee.WorkLogs
                            .Where(workLog =>
                                workLog.Date >= monthStart &&
                                workLog.Date < nextMonthStart))
                    .Include(department => department.Employees)
                        .ThenInclude(employee => employee.LeaveRequests
                            .Where(request =>
                                request.Status == LeaveStatus.Pending ||
                                request.Status == LeaveStatus.Approved))
                            .ThenInclude(request => request.LeaveType)
                    .OrderBy(department => department.Name)
                    .ToListAsync();

                var pendingApprovals = departments
                    .SelectMany(department => department.Employees
                        .SelectMany(employee => employee.LeaveRequests
                            .Where(request => request.Status == LeaveStatus.Pending)
                            .Select(request => new PendingLeaveApprovalViewModel
                            {
                                Id = request.Id,
                                Employee = employee,
                                DepartmentName = department.Name,
                                LeaveTypeName = request.LeaveType.Name,
                                StartDate = request.StartDate,
                                EndDate = request.EndDate,
                                WorkingDaysCount = request.WorkingDaysCount,
                                Status = request.Status,
                                HasDepartmentOverlap = department.HasOverlappingLeave(
                                    request.StartDate,
                                    request.EndDate,
                                    request.Id)
                            })))
                    .OrderBy(approval => approval.StartDate)
                    .ThenBy(approval => approval.Employee.LastName)
                    .ThenBy(approval => approval.Employee.FirstName)
                    .ToList();

                var absencesByDepartment = departments
                    .Select(department => new DepartmentAbsenceGroupViewModel
                    {
                        DepartmentName = department.Name,
                        Absences = department.Employees
                            .SelectMany(employee => employee.LeaveRequests
                                .Where(request =>
                                    request.Status == LeaveStatus.Approved &&
                                    request.EndDate >= today &&
                                    request.StartDate <= absenceHorizon)
                                .Select(request => new ApprovedAbsenceViewModel
                                {
                                    EmployeeName = $"{employee.FirstName} {employee.LastName}",
                                    LeaveTypeName = request.LeaveType.Name,
                                    StartDate = request.StartDate,
                                    EndDate = request.EndDate,
                                    WorkingDaysCount = request.WorkingDaysCount,
                                    Status = request.Status
                                }))
                            .OrderBy(absence => absence.StartDate)
                            .ThenBy(absence => absence.EmployeeName)
                            .ToList()
                    })
                    .Where(group => group.Absences.Count > 0)
                    .ToList();

                var departmentOverviews = departments
                    .Select(department =>
                    {
                        var currentLeaveRequests = department.Employees
                            .SelectMany(employee => employee.LeaveRequests)
                            .Where(request =>
                                request.StartDate <= today &&
                                request.EndDate >= today &&
                                (request.Status == LeaveStatus.Pending ||
                                 request.Status == LeaveStatus.Approved))
                            .ToList();

                        return new DepartmentOverviewViewModel
                        {
                            Name = department.Name,
                            EmployeeCount = department.Employees.Count,
                            HasCurrentLeaveOverlap = currentLeaveRequests.Any(request =>
                                department.HasOverlappingLeave(today, today, request.Id)),
                            MonthlyRegularHours = department.Employees
                                .Sum(employee => employee.CalculateTotalRegularHours()),
                            MonthlyOvertimeHours = department.Employees
                                .Sum(employee => employee.CalculateTotalOvertimeHours(
                                    monthStart,
                                    nextMonthStart.AddDays(-1)))
                        };
                    })
                    .ToList();

                var leaveTypeRequests = await _context.LeaveTypes
                    .AsNoTracking()
                    .OrderBy(leaveType => leaveType.Name)
                    .Select(leaveType => new
                    {
                        leaveType.Name,
                        RequestCount = leaveType.LeaveRequests.Count(request =>
                            request.Employee.DepartmentId == manager.DepartmentId)
                    })
                    .ToListAsync();

                return View(new HomeViewModel
                {
                    PendingLeaveApprovals = pendingApprovals,
                    AbsencesByDepartment = absencesByDepartment,
                    Departments = departmentOverviews,
                    DepartmentChartLabels = departmentOverviews
                        .Select(department => department.Name)
                        .ToList(),
                    RegularHoursByDepartment = departmentOverviews
                        .Select(department => department.MonthlyRegularHours)
                        .ToList(),
                    OvertimeHoursByDepartment = departmentOverviews
                        .Select(department => department.MonthlyOvertimeHours)
                        .ToList(),
                    LeaveTypeChartLabels = leaveTypeRequests
                        .Select(leaveType => leaveType.Name)
                        .ToList(),
                    LeaveRequestCountsByType = leaveTypeRequests
                        .Select(leaveType => leaveType.RequestCount)
                        .ToList()
                });
            }

            if (User.IsInRole("Employee"))
            {
                var employee = await EmployeeAccess.GetCurrentProfileAsync(
                    _context,
                    _userManager,
                    User);
                if (employee is null)
                {
                    return NotFound();
                }

                return RedirectToAction("Index", "Dashboard");
            }

            return Forbid();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [Route("Home/StatusCode/{code:int}")]
        public IActionResult StatusCodePage(int code)
        {
            Response.StatusCode = code;
            return View("StatusCode", code);
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
