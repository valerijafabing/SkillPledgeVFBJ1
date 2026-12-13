namespace SkillPledgeVFBJ1.ViewModels;

public class EmployeeDirectoryViewModel
{
    public IReadOnlyList<EmployeeCardViewModel> Items { get; init; } = [];

    public int Page { get; init; }

    public int PageCount { get; init; }

    public int TotalCount { get; init; }

    public string Search { get; init; } = string.Empty;

    public int DepartmentId { get; init; }

    public string DepartmentName { get; init; } = string.Empty;

    public string Sort { get; init; } = "name";
}

public class EmployeeCardViewModel
{
    public int Id { get; init; }

    public string FirstName { get; init; } = string.Empty;

    public string LastName { get; init; } = string.Empty;

    public string DepartmentName { get; init; } = string.Empty;

    public bool IsManager { get; init; }

    public int TeamSize { get; init; }

    public int EntitlementDays { get; init; }

    public int UsedVacationDays { get; init; }

    public int RemainingVacationDays { get; init; }

    public double VacationUsedPercentage { get; init; }

    public double TotalWorkedHours { get; init; }

    public double TotalOvertimeHours { get; init; }

    public double MonthlyOvertimeHours { get; init; }

    public double MonthlyBonus { get; init; }

    public double ManagerAllowance { get; init; }
}
