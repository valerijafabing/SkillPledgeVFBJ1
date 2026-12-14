using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class NotificationAndPreferenceTests
{
    [Fact]
    public async Task Notification_reads_and_unread_counts_are_limited_to_the_recipient()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"NotificationOwnership_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        context.Users.AddRange(CreateUser("user-a"), CreateUser("user-b"));
        context.Notifications.AddRange(
            CreateNotification("user-a", "leave-request:42"),
            CreateNotification("user-a", "department-calendar"),
            CreateNotification("user-a", "https://example.test/unsafe"),
            CreateNotification("user-b", "leave-request:99"));
        await context.SaveChangesAsync();
        var service = new NotificationService(context);

        var userNotifications = await service.GetForUserAsync("user-a");
        var foreignNotification = await context.Notifications
            .SingleAsync(notification => notification.RecipientUserId == "user-b");
        var foreignReadResult = await service.MarkAsReadAsync(foreignNotification.Id, "user-a");
        await service.MarkAllAsReadAsync("user-a");

        Assert.Equal(3, userNotifications.Notifications.Count);
        Assert.Equal(3, userNotifications.UnreadCount);
        Assert.Contains(userNotifications.Notifications, notification =>
            notification.Destination == "/LeaveRequests");
        Assert.Contains(userNotifications.Notifications, notification =>
            notification.Destination == "/LeaveRequests/LeaveCalendar");
        Assert.Contains(userNotifications.Notifications, notification =>
            notification.Destination == "/Notifications");
        Assert.False(foreignReadResult);
        Assert.Equal(0, await service.GetUnreadCountAsync("user-a"));
        Assert.Equal(1, await service.GetUnreadCountAsync("user-b"));
        Assert.False(foreignNotification.IsRead);
    }

    [Fact]
    public async Task Dashboard_preferences_validate_allowlisted_keys_and_reset_to_defaults()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"DashboardPreferences_{Guid.NewGuid():N}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        context.Users.AddRange(CreateUser("employee"), CreateUser("other"));
        await context.SaveChangesAsync();
        var service = new DashboardPreferenceService(context);
        var defaults = await service.GetPreferencesAsync("employee", isManager: false);
        var submitted = defaults.Widgets
            .Select((widget, index) => new DashboardWidgetPreferenceInputViewModel
            {
                Key = widget.Key,
                IsVisible = widget.Key != "summary",
                SortOrder = index == 0 ? 1 : index == 1 ? 0 : index
            })
            .ToList();
        var invalid = submitted
            .Select(widget => new DashboardWidgetPreferenceInputViewModel
            {
                Key = widget.Key,
                IsVisible = widget.IsVisible,
                SortOrder = widget.SortOrder
            })
            .ToList();
        invalid[0].Key = "unauthorized-widget";

        Assert.True(await service.SaveAsync("employee", isManager: false, submitted));
        Assert.False(await service.SaveAsync("employee", isManager: false, invalid));
        var saved = await service.GetPreferencesAsync("employee", isManager: false);
        Assert.Equal("shift", saved.Widgets[0].Key);
        Assert.False(saved.Widgets.Single(widget => widget.Key == "summary").IsVisible);

        var managerDefaults = await service.GetPreferencesAsync("employee", isManager: true);
        Assert.True(await service.SaveAsync(
            "employee",
            isManager: true,
            managerDefaults.Widgets.Select((widget, index) => new DashboardWidgetPreferenceInputViewModel
            {
                Key = widget.Key,
                IsVisible = widget.Key != "pending-approvals",
                SortOrder = index
            }).ToList()));

        await service.ResetAsync("employee", isManager: false);
        var reset = await service.GetPreferencesAsync("employee", isManager: false);
        Assert.All(reset.Widgets, widget => Assert.True(widget.IsVisible));
        Assert.Equal(Enumerable.Range(0, reset.Widgets.Count), reset.Widgets.Select(widget => widget.SortOrder));
        Assert.False((await service.GetPreferencesAsync("employee", isManager: true))
            .Widgets.Single(widget => widget.Key == "pending-approvals").IsVisible);
        Assert.All(
            (await service.GetPreferencesAsync("other", isManager: false)).Widgets,
            widget => Assert.True(widget.IsVisible));
    }

    private static IdentityUser CreateUser(string id) =>
        new()
        {
            Id = id,
            UserName = $"{id}@example.test",
            NormalizedUserName = $"{id}@EXAMPLE.TEST"
        };

    private static Notification CreateNotification(string userId, string? relatedEntityRef) =>
        new()
        {
            RecipientUserId = userId,
            NotificationType = NotificationType.NewLeaveRequest,
            Message = "New leave request",
            RelatedEntityRef = relatedEntityRef,
            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        };
}
