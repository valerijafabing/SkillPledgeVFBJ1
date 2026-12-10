using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;
using System.Diagnostics;

namespace SkillPledgeVFBJ1.Controllers
{
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;

        public HomeController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            if (User.IsInRole("Employee"))
            {
                return RedirectToAction("Index", "Dashboard");
            }

            var today = DateOnly.FromDateTime(DateTime.Today);
            var departments = await _context.Departments
                .AsNoTracking()
                .AsSplitQuery()
                .Include(department => department.Employees)
                    .ThenInclude(employee => employee.WorkLogs)
                .Include(department => department.Employees)
                    .ThenInclude(employee => employee.LeaveRequests
                        .Where(request =>
                            request.EndDate >= today &&
                            (request.Status == LeaveStatus.Pending ||
                             request.Status == LeaveStatus.Approved)))
                .OrderBy(department => department.Name)
                .ToListAsync();

            var employees = departments
                .SelectMany(department => department.Employees)
                .ToList();
            var pendingLeaveRequests = await _context.LeaveRequests
                .CountAsync(request => request.Status == LeaveStatus.Pending);

            var model = new HomeViewModel
            {
                TotalEmployees = employees.Count,
                TotalWorkedHours = employees.Sum(employee => employee.CalculateTotalWorkedHours()),
                TotalOvertimeHours = employees.Sum(employee => employee.CalculateTotalOvertimeHours()),
                PendingLeaveRequests = pendingLeaveRequests,
                Departments = departments
                    .Select(department => new DepartmentOverviewViewModel
                    {
                        Name = department.Name,
                        EmployeeCount = department.Employees.Count,
                        HasOverlappingLeave = department.Employees
                            .SelectMany(employee => employee.LeaveRequests)
                            .Any(request => department.HasOverlappingLeave(
                                request.StartDate,
                                request.EndDate,
                                request.Id))
                    })
                    .ToList()
            };

            return View(model);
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
