namespace SkillPledgeVFBJ1.ViewModels;

public sealed class LeavePlannerPreviewViewModel
{
    public DateOnly? StartDate { get; init; }

    public DateOnly? EndDate { get; init; }

    public int WorkingDays { get; init; }

    public int BalanceYear { get; init; }

    public int CurrentAnnualLeaveBalance { get; init; }

    public int EstimatedRemainingBalance { get; init; }

    public bool HasDepartmentConflict { get; init; }

    public bool IsValid { get; init; }

    public IReadOnlyList<string> ValidationMessages { get; init; } = [];
}

public sealed class LeavePlannerPreviewInputViewModel
{
    public int? LeaveTypeId { get; set; }

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}
