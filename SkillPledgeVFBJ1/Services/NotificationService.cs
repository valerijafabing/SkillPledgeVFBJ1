using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public sealed class NotificationService(ApplicationDbContext context) : INotificationService
{
    private const int PageSize = 50;

    public async Task<NotificationListViewModel> GetForUserAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var notifications = await context.Notifications
            .AsNoTracking()
            .Where(notification => notification.RecipientUserId == userId)
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Take(PageSize)
            .Select(notification => new
            {
                notification.Id,
                notification.NotificationType,
                notification.Message,
                notification.RelatedEntityRef,
                notification.CreatedAtUtc,
                notification.IsRead
            })
            .ToListAsync(cancellationToken);

        return new NotificationListViewModel
        {
            Notifications = notifications
                .Select(notification => new NotificationListItemViewModel
                {
                    Id = notification.Id,
                    Type = notification.NotificationType,
                    Message = notification.Message,
                    CreatedAtUtc = notification.CreatedAtUtc,
                    IsRead = notification.IsRead,
                    Destination = GetSafeDestination(notification.RelatedEntityRef)
                })
                .ToList(),
            UnreadCount = await GetUnreadCountAsync(userId, cancellationToken)
        };
    }

    public Task<int> GetUnreadCountAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        context.Notifications
            .AsNoTracking()
            .CountAsync(
                notification => notification.RecipientUserId == userId && !notification.IsRead,
                cancellationToken);

    public async Task<bool> MarkAsReadAsync(
        int notificationId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var notification = await context.Notifications
            .SingleOrDefaultAsync(
                item => item.Id == notificationId && item.RecipientUserId == userId,
                cancellationToken);
        if (notification is null)
        {
            return false;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await context.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task MarkAllAsReadAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var unreadNotifications = await context.Notifications
            .Where(notification =>
                notification.RecipientUserId == userId &&
                !notification.IsRead)
            .ToListAsync(cancellationToken);

        foreach (var notification in unreadNotifications)
        {
            notification.IsRead = true;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private static string GetSafeDestination(string? relatedEntityRef)
    {
        if (relatedEntityRef == "department-calendar")
        {
            return "/LeaveRequests/LeaveCalendar";
        }

        if (relatedEntityRef == "leave-request-list")
        {
            return "/LeaveRequests";
        }

        if (relatedEntityRef is not null &&
            relatedEntityRef.StartsWith("leave-request:", StringComparison.Ordinal) &&
            int.TryParse(relatedEntityRef.AsSpan("leave-request:".Length), out _))
        {
            return "/LeaveRequests";
        }

        return "/Notifications";
    }
}
