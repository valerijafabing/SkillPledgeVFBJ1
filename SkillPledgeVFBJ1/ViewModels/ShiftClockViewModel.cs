namespace SkillPledgeVFBJ1.ViewModels;

public sealed class ShiftClockViewModel
{
    public DateTime? StartedAtLocal { get; set; }

    public long? StartedAtUnixMilliseconds { get; set; }

    public string? Message { get; set; }

    public bool MessageIsError { get; set; }

    public bool IsVisible { get; set; } = true;

    public int SortOrder { get; set; } = int.MaxValue;

    public bool IsActive => StartedAtLocal.HasValue;
}
