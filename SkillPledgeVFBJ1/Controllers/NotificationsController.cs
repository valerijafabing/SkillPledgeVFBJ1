using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SkillPledgeVFBJ1.Services;

namespace SkillPledgeVFBJ1.Controllers;

[Authorize(Roles = "Manager,Employee")]
public sealed class NotificationsController(
    UserManager<IdentityUser> userManager,
    INotificationService notificationService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        return View(await notificationService.GetForUserAsync(user.Id));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (!await notificationService.MarkAsReadAsync(id, user.Id))
        {
            return NotFound();
        }

        TempData["StatusMessage"] = "Notification marked as read.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllAsRead()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        await notificationService.MarkAllAsReadAsync(user.Id);
        TempData["StatusMessage"] = "All notifications marked as read.";
        return RedirectToAction(nameof(Index));
    }
}
