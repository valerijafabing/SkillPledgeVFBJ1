using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public sealed class DashboardPreferencesController(
    UserManager<IdentityUser> userManager,
    IDashboardPreferenceService dashboardPreferenceService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        return View(await dashboardPreferenceService.GetPreferencesAsync(
            user.Id,
            User.IsInRole("Manager")));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(SaveDashboardPreferencesViewModel model)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid ||
            !await dashboardPreferenceService.SaveAsync(
                user.Id,
                User.IsInRole("Manager"),
                model.Widgets))
        {
            TempData["Error"] = "Dashboard preferences were invalid and were not saved.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Message"] = "Dashboard preferences saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        await dashboardPreferenceService.ResetAsync(user.Id, User.IsInRole("Manager"));
        TempData["Message"] = "Dashboard preferences reset to defaults.";
        return RedirectToAction(nameof(Index));
    }
}
