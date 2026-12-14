using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public class DashboardViewModel
{
    public IReadOnlyList<DashboardWidgetPreferenceViewModel> WidgetPreferences { get; set; } = [];

    public DashboardEmployeeViewModel Employee { get; init; } = new();

    public IReadOnlyList<DashboardWorkLogViewModel> WorkLogs { get; init; } = [];

    public IReadOnlyList<DashboardWorkLogViewModel> RecentWorkLogs { get; init; } = [];

    public IReadOnlyList<DashboardLeaveRequestViewModel> LeaveRequests { get; init; } = [];

    public IReadOnlyList<DashboardLeaveRequestViewModel> RecentLeaveRequests { get; init; } = [];

    public IReadOnlyList<DashboardLeaveRequestViewModel> UpcomingApprovedLeave { get; init; } = [];

    public IReadOnlyList<DashboardActivityViewModel> RecentActivity { get; init; } = [];

    public DashboardLeaveBalanceViewModel LeaveBalance { get; init; } = new();

    public int RemainingVacationDays => LeaveBalance.RemainingDays;

    public DateOnly CurrentDate { get; init; }

    public double TotalWorkedHours { get; init; }

    public double TotalOvertimeHours { get; init; }

    public double WeeklyWorkedHours { get; init; }

    public double PreviousWeekWorkedHours { get; init; }

    public double WeeklyHoursDifference { get; init; }

    public bool HasPreviousWeekComparison { get; init; }

    public double MonthlyWorkedHours { get; init; }

    public int MonthlyWorkdaysCount { get; init; }

    public double YearToDateWorkedHours { get; init; }

    public double YearToDateOvertimeHours { get; init; }

    public int YearToDateWorkLogCount { get; init; }

    public int PendingLeaveDays { get; init; }

    public string Greeting { get; init; } = "Hello";

    public string? SeasonalGreeting { get; set; }

    public string? SeasonalSupportingText { get; set; }

    public DateTime? ClockInStartedAt { get; init; }

    public long? ClockInStartedAtUnixMilliseconds { get; init; }

    public string? ClockMessage { get; set; }

    public bool ClockMessageIsError { get; set; }

    public bool IsWidgetVisible(string key) =>
        WidgetPreferences.FirstOrDefault(widget => widget.Key == key)?.IsVisible ?? true;

    public int GetWidgetOrder(string key) =>
        WidgetPreferences.FirstOrDefault(widget => widget.Key == key)?.SortOrder ?? int.MaxValue;
}

public class DashboardEmployeeViewModel
{
    public int EmployeeId { get; init; }

    public string FirstName { get; init; } = string.Empty;

    public string LastName { get; init; } = string.Empty;

    public string DepartmentName { get; init; } = string.Empty;

    public string AvatarInitials { get; init; } = string.Empty;
}

public class DashboardActivityViewModel
{
    public DateTimeOffset ActivityAt { get; init; }

    public DashboardWorkLogViewModel? WorkLog { get; init; }

    public DashboardLeaveRequestViewModel? LeaveRequest { get; init; }
}

public class DashboardWorkLogViewModel
{
    public int Id { get; init; }

    public DateOnly Date { get; init; }

    public TimeOnly StartTime { get; init; }

    public TimeOnly EndTime { get; init; }

    public int BreakDurationMinutes { get; init; }

    public double DurationHours { get; init; }

    public double RegularHours { get; init; }

    public double OvertimeHours { get; init; }
}

public class DashboardLeaveRequestViewModel
{
    public int Id { get; init; }

    public string LeaveTypeName { get; init; } = string.Empty;

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public int WorkingDaysCount { get; init; }

    public LeaveStatus Status { get; init; }

    public string? RejectionReason { get; init; }

    public bool HasDepartmentOverlap { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public int DaysUntilStart { get; init; }

    public bool IsCurrentlyActive { get; init; }
}

public class DashboardLeaveBalanceViewModel
{
    public int Year { get; init; }

    public int EntitlementDays { get; init; }

    public int UsedDays { get; init; }

    public int RemainingDays { get; init; }

    public double UsedPercentage { get; init; }
}
