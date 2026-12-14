using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.ViewModels;

public sealed class YourYearViewModel
{
    [Range(1, 9999)]
    public int Year { get; init; }

    public int CurrentYear { get; init; }

    public IReadOnlyList<int> AvailableYears { get; init; } = [];

    public double TotalWorkingHours { get; init; }

    public double OvertimeHours { get; init; }

    public int AnnualLeaveDaysUsed { get; init; }

    public int WorkLogCount { get; init; }

    public int ApprovedLeaveRequestCount { get; init; }

    public double AverageHoursPerRecordedWorkday { get; init; }
}
