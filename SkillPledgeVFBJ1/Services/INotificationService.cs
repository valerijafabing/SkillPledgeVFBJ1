using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public interface INotificationService
{
    Task<NotificationListViewModel> GetForUserAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<bool> MarkAsReadAsync(
        int notificationId,
        string userId,
        CancellationToken cancellationToken = default);

    Task MarkAllAsReadAsync(
        string userId,
        CancellationToken cancellationToken = default);
}
