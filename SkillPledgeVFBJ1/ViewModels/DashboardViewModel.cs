using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public class DashboardViewModel
{
    public Employee Employee { get; init; } = null!;

    public IReadOnlyList<WorkLog> WorkLogs { get; init; } = [];

    public IReadOnlyList<LeaveRequest> LeaveRequests { get; init; } = [];

    public int RemainingVacationDays { get; init; }

    public double TotalWorkedHours { get; init; }

    public double TotalOvertimeHours { get; init; }

    public DateTime? ClockInStartedAt { get; init; }

    public long? ClockInStartedAtUnixMilliseconds { get; init; }

    public string? ClockMessage { get; init; }

    public bool ClockMessageIsError { get; init; }
}
