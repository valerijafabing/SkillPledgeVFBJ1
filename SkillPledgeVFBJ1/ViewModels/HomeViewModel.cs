namespace SkillPledgeVFBJ1.ViewModels;

public class HomeViewModel
{
    public int TotalEmployees { get; init; }

    public double TotalWorkedHours { get; init; }

    public double TotalOvertimeHours { get; init; }

    public int PendingLeaveRequests { get; init; }

    public IReadOnlyList<DepartmentOverviewViewModel> Departments { get; init; } = [];
}

public class DepartmentOverviewViewModel
{
    public string Name { get; init; } = string.Empty;

    public int EmployeeCount { get; init; }

    public bool HasOverlappingLeave { get; init; }
}
