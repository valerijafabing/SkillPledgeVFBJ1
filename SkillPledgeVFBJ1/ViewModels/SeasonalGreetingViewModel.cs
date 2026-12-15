namespace SkillPledgeVFBJ1.ViewModels;

public sealed class SeasonalGreetingViewModel
{
    public string FirstName { get; init; } = string.Empty;

    public string Kicker { get; init; } = string.Empty;

    public string SupportingText { get; init; } = string.Empty;

    public bool ShowYearSummaryLink { get; init; }
}
