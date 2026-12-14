using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;
using System.Diagnostics;

namespace SkillPledgeVFBJ1.Controllers
{
    public class HomeController : Controller
    {
        private const string ClockMessageKey = "ClockMessage";
        private const string ClockMessageIsErrorKey = "ClockMessageIsError";

        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly IDashboardQueryService _dashboardQueryService;
        private readonly IDashboardPreferenceService _dashboardPreferenceService;

        public HomeController(
            ApplicationDbContext context,
            UserManager<IdentityUser> userManager,
            IDashboardQueryService dashboardQueryService,
            IDashboardPreferenceService dashboardPreferenceService)
        {
            _context = context;
            _userManager = userManager;
            _dashboardQueryService = dashboardQueryService;
            _dashboardPreferenceService = dashboardPreferenceService;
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

                var dashboard = await _dashboardQueryService.GetManagerHomeAsync(
                    manager.EmployeeId,
                    manager.DepartmentId);
                if (dashboard is not null)
                {
                    dashboard.WidgetPreferences = (await _dashboardPreferenceService.GetPreferencesAsync(
                        manager.UserId,
                        isManager: true)).Widgets;
                    dashboard.ShiftClock.IsVisible = dashboard.IsWidgetVisible("shift");
                    dashboard.ShiftClock.SortOrder = dashboard.GetWidgetOrder("shift");
                    dashboard.ShiftClock.Message = TempData[ClockMessageKey] as string;
                    dashboard.ShiftClock.MessageIsError =
                        TempData[ClockMessageIsErrorKey] as bool? ?? false;
                }

                return dashboard is null ? NotFound() : View(dashboard);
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
