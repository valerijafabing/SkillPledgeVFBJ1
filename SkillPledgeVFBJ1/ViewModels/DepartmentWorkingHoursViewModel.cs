namespace SkillPledgeVFBJ1.ViewModels;

public sealed class DepartmentWorkingHoursViewModel
{
    public string DepartmentName { get; init; } = string.Empty;

    public int Year { get; init; }

    public int Month { get; init; }

    public string ReportingPeriod { get; init; } = string.Empty;

    public double TotalRegularHours { get; init; }

    public double TotalOvertimeHours { get; init; }

    public IReadOnlyList<DepartmentWorkingHoursRowViewModel> WorkLogs { get; init; } = [];
}

public sealed class DepartmentWorkingHoursRowViewModel
{
    public int EmployeeId { get; init; }

    public string EmployeeName { get; init; } = string.Empty;

    public DateOnly Date { get; init; }

    public TimeOnly StartTime { get; init; }

    public TimeOnly EndTime { get; init; }

    public int BreakDurationMinutes { get; init; }

    public double RegularHours { get; init; }

    public double OvertimeHours { get; init; }
}
