using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SkillPledgeVFBJ1.Services;

namespace SkillPledgeVFBJ1.ViewComponents;

public sealed class NotificationCountViewComponent(
    UserManager<IdentityUser> userManager,
    INotificationService notificationService) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var user = await userManager.GetUserAsync(HttpContext.User);
        var unreadCount = user is null
            ? 0
            : await notificationService.GetUnreadCountAsync(user.Id);
        return View(unreadCount);
    }
}
