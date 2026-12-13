using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public class LeaveRequestListViewModel
{
    public IReadOnlyList<LeaveRequestListItemViewModel> Requests { get; init; } = [];

    public int Page { get; init; }

    public int PageCount { get; init; }

    public int TotalCount { get; init; }
}

public class LeaveRequestListItemViewModel
{
    public int Id { get; init; }

    public string EmployeeName { get; init; } = string.Empty;

    public string EmployeeUserId { get; init; } = string.Empty;

    public string LeaveTypeName { get; init; } = string.Empty;

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public int WorkingDaysCount { get; init; }

    public LeaveStatus Status { get; init; }

    public string? ReviewedByUserId { get; init; }

    public DateTime? ReviewedAt { get; init; }

    public string? Reason { get; init; }

    public string? RejectionReason { get; init; }
}
