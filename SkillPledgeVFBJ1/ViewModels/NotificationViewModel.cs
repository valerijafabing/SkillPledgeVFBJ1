using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public sealed class NotificationListViewModel
{
    public IReadOnlyList<NotificationListItemViewModel> Notifications { get; init; } = [];

    public int UnreadCount { get; init; }
}

public sealed class NotificationListItemViewModel
{
    public int Id { get; init; }

    public NotificationType Type { get; init; }

    public string Message { get; init; } = string.Empty;

    public DateTime CreatedAtUtc { get; init; }

    public bool IsRead { get; init; }

    public string Destination { get; init; } = "/Notifications";
}
