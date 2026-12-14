using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public class ManagerDashboardViewModel
{
    public IReadOnlyList<DashboardWidgetPreferenceViewModel> WidgetPreferences { get; set; } = [];

    public string Greeting { get; init; } = "Hello";

    public string ManagerFirstName { get; init; } = string.Empty;

    public string ManagerAvatarInitials { get; init; } = string.Empty;

    public ShiftClockViewModel ShiftClock { get; init; } = new();

    public string DepartmentName { get; init; } = string.Empty;

    public DateOnly CurrentDate { get; init; }

    public int EmployeeCount { get; init; }

    public int PendingLeaveCount { get; init; }

    public int EmployeesOnLeaveCount { get; init; }

    public int AvailableTodayCount { get; init; }

    public int UpcomingAbsenceCount { get; init; }

    public double MonthlyRegularHours { get; init; }

    public double MonthlyOvertimeHours { get; init; }

    public IReadOnlyList<DepartmentEmployeeSummaryViewModel> Employees { get; init; } = [];

    public IReadOnlyList<PendingLeaveApprovalViewModel> PendingLeaveApprovals { get; init; } = [];

    public IReadOnlyList<ApprovedAbsenceViewModel> UpcomingAbsences { get; init; } = [];

    public IReadOnlyList<string> DepartmentChartLabels { get; init; } = [];

    public IReadOnlyList<double> RegularHoursByDepartment { get; init; } = [];

    public IReadOnlyList<double> OvertimeHoursByDepartment { get; init; } = [];

    public IReadOnlyList<int> EmployeeCountsByDepartment { get; init; } = [];

    public IReadOnlyList<int> EmployeesOnLeaveByDepartment { get; init; } = [];

    public IReadOnlyList<string> LeaveTypeChartLabels { get; init; } = [];

    public IReadOnlyList<int> LeaveRequestCountsByType { get; init; } = [];

    public bool HasMonthlyOvertimeTrend { get; init; }

    public IReadOnlyList<string> MonthlyOvertimeTrendLabels { get; init; } = [];

    public IReadOnlyList<double> MonthlyOvertimeTrendHours { get; init; } = [];

    public IReadOnlyList<ManagerRecentActivityViewModel> RecentActivity { get; init; } = [];

    public bool IsWidgetVisible(string key) =>
        WidgetPreferences.FirstOrDefault(widget => widget.Key == key)?.IsVisible ?? true;

    public int GetWidgetOrder(string key) =>
        WidgetPreferences.FirstOrDefault(widget => widget.Key == key)?.SortOrder ?? int.MaxValue;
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

    public string AvatarInitials { get; init; } = string.Empty;

    public DashboardLeaveBalanceViewModel LeaveBalance { get; init; } = new();
}

public class ApprovedAbsenceViewModel
{
    public int EmployeeId { get; init; }

    public string EmployeeName { get; init; } = string.Empty;

    public string DepartmentName { get; init; } = string.Empty;

    public string LeaveTypeName { get; init; } = string.Empty;

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public int WorkingDaysCount { get; init; }

    public LeaveStatus Status { get; init; }
}

public class ManagerRecentActivityViewModel
{
    public string Title { get; init; } = string.Empty;

    public string EmployeeName { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    public DateTimeOffset ActivityAt { get; init; }
}

public class DepartmentEmployeeSummaryViewModel
{
    public int Id { get; init; }

    public string FirstName { get; init; } = string.Empty;

    public string LastName { get; init; } = string.Empty;

    public bool IsOnLeaveToday { get; init; }

    public DashboardLeaveBalanceViewModel LeaveBalance { get; init; } = new();

    public double MonthlyRegularHours { get; init; }

    public double MonthlyOvertimeHours { get; init; }
}
