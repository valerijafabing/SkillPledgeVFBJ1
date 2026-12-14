using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public sealed class DashboardPreferenceService(ApplicationDbContext context)
    : IDashboardPreferenceService
{
    private static readonly IReadOnlyList<WidgetDefinition> EmployeeWidgets =
    [
        new("summary", "Work and leave summary"),
        new("shift", "Current shift"),
        new("quick-actions", "Quick actions"),
        new("leave-planning", "Leave balance and upcoming leave"),
        new("recent-activity", "Recent activity"),
        new("year-summary", "Your year at SkillPledge")
    ];

    private static readonly IReadOnlyList<WidgetDefinition> ManagerWidgets =
    [
        new("summary", "Department summary"),
        new("shift", "Current shift"),
        new("pending-approvals", "Pending approvals"),
        new("department-overview", "Department overview"),
        new("team-coverage", "Team coverage and analytics"),
        new("recent-activity", "Recent activity"),
        new("quick-actions", "Quick actions")
    ];

    public async Task<DashboardPreferencesViewModel> GetPreferencesAsync(
        string userId,
        bool isManager,
        CancellationToken cancellationToken = default)
    {
        var definitions = GetDefinitions(isManager);
        var allowedKeys = definitions.Select(definition => definition.Key)
            .ToHashSet(StringComparer.Ordinal);
        var storedRows = await context.DashboardWidgetPreferences
            .AsNoTracking()
            .Where(preference => preference.UserId == userId)
            .ToListAsync(cancellationToken);
        var stored = storedRows
            .Where(preference => allowedKeys.Contains(preference.WidgetKey))
            .ToDictionary(preference => preference.WidgetKey, StringComparer.Ordinal);

        return new DashboardPreferencesViewModel
        {
            Widgets = definitions
                .Select((definition, defaultOrder) =>
                    stored.TryGetValue(definition.Key, out var preference)
                        ? new DashboardWidgetPreferenceViewModel
                        {
                            Key = definition.Key,
                            Label = definition.Label,
                            IsVisible = preference.IsVisible,
                            SortOrder = preference.SortOrder
                        }
                        : new DashboardWidgetPreferenceViewModel
                        {
                            Key = definition.Key,
                            Label = definition.Label,
                            IsVisible = true,
                            SortOrder = defaultOrder
                        })
                .OrderBy(widget => widget.SortOrder)
                .ThenBy(widget => definitions.ToList().FindIndex(
                    definition => definition.Key == widget.Key))
                .ToList()
        };
    }

    public async Task<bool> SaveAsync(
        string userId,
        bool isManager,
        IReadOnlyList<DashboardWidgetPreferenceInputViewModel> widgets,
        CancellationToken cancellationToken = default)
    {
        var definitions = GetDefinitions(isManager);
        var allowedKeys = definitions.Select(definition => definition.Key).ToHashSet(
            StringComparer.Ordinal);

        if (widgets.Count != definitions.Count ||
            widgets.Any(widget =>
                !allowedKeys.Contains(widget.Key) ||
                widget.SortOrder < 0 ||
                widget.SortOrder >= definitions.Count) ||
            widgets.Select(widget => widget.Key).Distinct(StringComparer.Ordinal).Count() != definitions.Count ||
            widgets.Select(widget => widget.SortOrder).Distinct().Count() != definitions.Count)
        {
            return false;
        }

        var existing = await context.DashboardWidgetPreferences
            .Where(preference => preference.UserId == userId)
            .ToListAsync(cancellationToken);
        var byKey = existing.ToDictionary(preference => preference.WidgetKey, StringComparer.Ordinal);

        foreach (var widget in widgets)
        {
            if (!byKey.TryGetValue(widget.Key, out var preference))
            {
                preference = new DashboardWidgetPreference
                {
                    UserId = userId,
                    WidgetKey = widget.Key
                };
                context.DashboardWidgetPreferences.Add(preference);
            }

            preference.IsVisible = widget.IsVisible;
            preference.SortOrder = widget.SortOrder;
        }

        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task ResetAsync(
        string userId,
        bool isManager,
        CancellationToken cancellationToken = default)
    {
        var allowedKeys = GetDefinitions(isManager)
            .Select(definition => definition.Key)
            .ToHashSet(StringComparer.Ordinal);
        var preferences = await context.DashboardWidgetPreferences
            .Where(preference => preference.UserId == userId)
            .ToListAsync(cancellationToken);
        context.DashboardWidgetPreferences.RemoveRange(
            preferences.Where(preference => allowedKeys.Contains(preference.WidgetKey)));
        await context.SaveChangesAsync(cancellationToken);
    }

    private static IReadOnlyList<WidgetDefinition> GetDefinitions(bool isManager) =>
        isManager ? ManagerWidgets : EmployeeWidgets;

    private sealed record WidgetDefinition(string Key, string Label);
}
