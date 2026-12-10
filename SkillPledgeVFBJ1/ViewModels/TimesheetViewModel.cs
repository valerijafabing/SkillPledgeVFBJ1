namespace SkillPledgeVFBJ1.ViewModels;

public class TimesheetViewModel
{
    public string EmployeeFullName { get; init; } = string.Empty;

    public string OIB { get; init; } = string.Empty;

    public string DepartmentName { get; init; } = string.Empty;

    public string Role { get; init; } = string.Empty;

    public int Year { get; init; }

    public int Month { get; init; }

    public string ReportingPeriod { get; init; } = string.Empty;

    public int RemainingVacationDays { get; init; }

    public int AnnualVacationEntitlement { get; init; }

    public int UsedVacationDays { get; init; }

    public IReadOnlyList<TimesheetWorkLogViewModel> WorkLogs { get; init; } = [];

    public IReadOnlyList<TimesheetLeaveRequestViewModel> ApprovedLeaveRequests { get; init; } = [];

    public double TotalRegularHours => WorkLogs.Sum(workLog => workLog.RegularHours);

    public double TotalOvertimeHours => WorkLogs.Sum(workLog => workLog.OvertimeHours);
}

public class TimesheetWorkLogViewModel
{
    public DateOnly Date { get; init; }

    public TimeOnly CheckIn { get; init; }

    public TimeOnly CheckOut { get; init; }

    public int BreakDurationMinutes { get; init; }

    public double RegularHours { get; init; }

    public double OvertimeHours { get; init; }

    public string? Note { get; init; }
}

public class TimesheetLeaveRequestViewModel
{
    public string LeaveTypeName { get; init; } = string.Empty;

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public int WorkingDaysCount { get; init; }
}
