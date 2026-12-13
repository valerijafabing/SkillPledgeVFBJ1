using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public class HomeViewModel
{
    public IReadOnlyList<PendingLeaveApprovalViewModel> PendingLeaveApprovals { get; init; } = [];

    public IReadOnlyList<DepartmentAbsenceGroupViewModel> AbsencesByDepartment { get; init; } = [];

    public IReadOnlyList<DepartmentOverviewViewModel> Departments { get; init; } = [];

    public IReadOnlyList<string> DepartmentChartLabels { get; init; } = [];

    public IReadOnlyList<double> RegularHoursByDepartment { get; init; } = [];

    public IReadOnlyList<double> OvertimeHoursByDepartment { get; init; } = [];

    public IReadOnlyList<string> LeaveTypeChartLabels { get; init; } = [];

    public IReadOnlyList<int> LeaveRequestCountsByType { get; init; } = [];
}

public class PendingLeaveApprovalViewModel
{
    public int Id { get; init; }

    public HomeEmployeeViewModel Employee { get; init; } = new();

    public string DepartmentName { get; init; } = string.Empty;

    public string LeaveTypeName { get; init; } = string.Empty;

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public int WorkingDaysCount { get; init; }

    public LeaveStatus Status { get; init; }

    public bool HasDepartmentOverlap { get; init; }
}

public class HomeEmployeeViewModel
{
    public string FirstName { get; init; } = string.Empty;

    public string LastName { get; init; } = string.Empty;

    public DashboardLeaveBalanceViewModel LeaveBalance { get; init; } = new();
}

public class DepartmentAbsenceGroupViewModel
{
    public string DepartmentName { get; init; } = string.Empty;

    public IReadOnlyList<ApprovedAbsenceViewModel> Absences { get; init; } = [];
}

public class ApprovedAbsenceViewModel
{
    public string EmployeeName { get; init; } = string.Empty;

    public string LeaveTypeName { get; init; } = string.Empty;

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public int WorkingDaysCount { get; init; }

    public LeaveStatus Status { get; init; }
}

public class DepartmentOverviewViewModel
{
    public string Name { get; init; } = string.Empty;

    public int EmployeeCount { get; init; }

    public bool HasCurrentLeaveOverlap { get; init; }

    public double MonthlyRegularHours { get; init; }

    public double MonthlyOvertimeHours { get; init; }
}
