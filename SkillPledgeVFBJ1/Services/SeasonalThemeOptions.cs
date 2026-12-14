namespace SkillPledgeVFBJ1.Services;

public sealed class SeasonalThemeOptions
{
    public const string SectionName = "SeasonalTheme";

    public bool Enabled { get; set; } = true;

    public int StartMonth { get; set; } = 12;

    public int StartDay { get; set; } = 1;

    public int EndMonth { get; set; } = 1;

    public int EndDay { get; set; } = 6;

    public bool HasValidWindow()
    {
        try
        {
            _ = new DateOnly(2000, StartMonth, StartDay);
            _ = new DateOnly(2000, EndMonth, EndDay);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
