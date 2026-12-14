using Microsoft.AspNetCore.Mvc.Rendering;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.ViewModels;

public class LeaveCalendarViewModel
{
    public int Year { get; init; }

    public int Month { get; init; }

    public string MonthLabel { get; init; } = string.Empty;

    public string PeriodLabel { get; init; } = string.Empty;

    public string ViewMode { get; init; } = "month";

    public DateOnly SelectedDate { get; init; }

    public DateOnly Today { get; init; }

    public int? DepartmentId { get; init; }

    public int? LeaveTypeId { get; init; }

    public IReadOnlyList<LeaveCalendarDepartmentViewModel> Departments { get; init; } = [];

    public IReadOnlyList<LeaveCalendarDayViewModel> Days { get; init; } = [];

    public IReadOnlyList<LeaveCalendarRequestViewModel> Requests { get; init; } = [];

    public IReadOnlyList<SelectListItem> LeaveTypeOptions { get; init; } = [];

    public bool HasPreviousMonth { get; init; }

    public bool HasPreviousPeriod { get; init; }

    public int PreviousYear { get; init; }

    public int PreviousMonth { get; init; }

    public bool HasNextMonth { get; init; }

    public bool HasNextPeriod { get; init; }

    public int NextYear { get; init; }

    public int NextMonth { get; init; }

    public DateOnly PreviousDate { get; init; }

    public DateOnly NextDate { get; init; }

    public IReadOnlyList<SelectListItem> DepartmentOptions => Departments
        .Select(department => new SelectListItem(
            department.Name,
            department.Id.ToString(),
            department.Id == DepartmentId))
        .ToList();
}

public class LeaveCalendarDepartmentViewModel
{
    public int Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public IReadOnlyList<LeaveCalendarEmployeeViewModel> Employees { get; set; } = [];
}

public class LeaveCalendarEmployeeViewModel
{
    public int Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Initials { get; init; } = string.Empty;

    public IReadOnlyDictionary<int, LeaveCalendarCellViewModel> CellsByDay { get; init; } =
        new Dictionary<int, LeaveCalendarCellViewModel>();
}

public class LeaveCalendarDayViewModel
{
    public DateOnly Date { get; init; }

    public bool IsToday { get; init; }

    public IReadOnlyList<string> OverlapDepartments { get; init; } = [];

    public bool IsWeekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}

public class LeaveCalendarCellViewModel
{
    public bool IsApproved { get; init; }

    public bool IsPending { get; init; }

    public string Tooltip { get; init; } = string.Empty;
}

public class LeaveCalendarRequestViewModel
{
    public int EmployeeId { get; init; }

    public int DepartmentId { get; init; }

    public string DepartmentName { get; init; } = string.Empty;

    public string EmployeeName { get; init; } = string.Empty;

    public string EmployeeFirstName { get; init; } = string.Empty;

    public string EmployeeLastName { get; init; } = string.Empty;

    public string EmployeeInitials { get; init; } = string.Empty;

    public int LeaveTypeId { get; init; }

    public DateOnly StartDate { get; init; }

    public DateOnly EndDate { get; init; }

    public string LeaveTypeName { get; init; } = string.Empty;

    public LeaveStatus Status { get; init; }

    public bool HasDepartmentOverlap { get; init; }
}
