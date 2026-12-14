namespace SkillPledgeVFBJ1.ViewModels;

public sealed class DashboardPreferencesViewModel
{
    public IReadOnlyList<DashboardWidgetPreferenceViewModel> Widgets { get; init; } = [];
}

public sealed class DashboardWidgetPreferenceViewModel
{
    public string Key { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    public bool IsVisible { get; init; }

    public int SortOrder { get; init; }
}

public sealed class SaveDashboardPreferencesViewModel
{
    public List<DashboardWidgetPreferenceInputViewModel> Widgets { get; set; } = [];
}

public sealed class DashboardWidgetPreferenceInputViewModel
{
    public string Key { get; set; } = string.Empty;

    public bool IsVisible { get; set; }

    public int SortOrder { get; set; }
}
