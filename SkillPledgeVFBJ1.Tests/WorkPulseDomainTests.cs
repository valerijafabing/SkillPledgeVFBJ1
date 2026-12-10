using System.ComponentModel.DataAnnotations;
using SkillPledgeVFBJ1.Models;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class WorkPulseDomainTests
{
    [Fact]
    public void Multiple_work_logs_on_one_day_allocate_daily_overtime_once()
    {
        var employee = new Employee();
        var firstLog = CreateWorkLog(1, new DateOnly(2026, 6, 1), 8, 13);
        var secondLog = CreateWorkLog(2, new DateOnly(2026, 6, 1), 14, 18);
        employee.WorkLogs = [firstLog, secondLog];
        firstLog.Employee = employee;
        secondLog.Employee = employee;

        var breakdowns = employee.CalculateWorkLogHourBreakdowns();

        Assert.Equal(9, employee.CalculateTotalWorkedHours());
        Assert.Equal(8, employee.CalculateTotalRegularHours());
        Assert.Equal(1, employee.CalculateTotalOvertimeHours());
        Assert.Equal(0, breakdowns[firstLog].OvertimeHours);
        Assert.Equal(1, breakdowns[secondLog].OvertimeHours);
        Assert.Equal(1, secondLog.CalculateOvertimeHours());
    }

    [Fact]
    public void Multiple_days_sum_each_days_overtime()
    {
        var firstDay = new DateOnly(2026, 6, 1);
        var employee = new Employee
        {
            WorkLogs =
            [
                CreateWorkLog(1, firstDay, 8, 17),
                CreateWorkLog(2, firstDay.AddDays(1), 8, 18)
            ]
        };

        Assert.Equal(3, employee.CalculateTotalOvertimeHours());
        Assert.Equal(16, employee.CalculateTotalRegularHours());
    }

    [Fact]
    public void Break_duration_is_deducted_and_cannot_exceed_shift_length()
    {
        var log = new WorkLog
        {
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(17, 0),
            BreakDurationMinutes = 60
        };
        var invalidLog = new WorkLog
        {
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            BreakDurationMinutes = 61
        };
        var negativeBreakLog = new WorkLog
        {
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            BreakDurationMinutes = -1
        };
        var validationResults = new List<ValidationResult>();
        var negativeBreakValidationResults = new List<ValidationResult>();

        Assert.Equal(8, log.CalculateDurationHours());
        Assert.False(Validator.TryValidateObject(
            invalidLog,
            new ValidationContext(invalidLog),
            validationResults,
            validateAllProperties: true));
        Assert.Contains(
            validationResults,
            result => result.MemberNames.Contains(nameof(WorkLog.BreakDurationMinutes)));
        Assert.False(Validator.TryValidateObject(
            negativeBreakLog,
            new ValidationContext(negativeBreakLog),
            negativeBreakValidationResults,
            validateAllProperties: true));
        Assert.Contains(
            negativeBreakValidationResults,
            result => result.MemberNames.Contains(nameof(WorkLog.BreakDurationMinutes)));
    }

    [Fact]
    public void Shifts_with_no_excess_over_standard_hours_have_no_overtime()
    {
        var employee = new Employee
        {
            WorkLogs = [CreateWorkLog(1, new DateOnly(2026, 6, 1), 8, 15)]
        };

        Assert.Equal(0, employee.CalculateTotalOvertimeHours());
    }

    [Fact]
    public void Only_approved_vacation_deducting_requests_reduce_annual_balance()
    {
        var employee = CreateEmployee(
            CreateLeave(1, new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), LeaveStatus.Approved, true),
            CreateLeave(2, new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 4), LeaveStatus.Pending, true),
            CreateLeave(3, new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 3), LeaveStatus.Rejected, true),
            CreateLeave(4, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 9), LeaveStatus.Approved, false));

        Assert.Equal(20, employee.CalculateAnnualVacationEntitlement(2026));
        Assert.Equal(5, employee.CalculateUsedVacationDays(2026));
        Assert.Equal(15, employee.CalculateRemainingVacationDays(2026));
    }

    [Fact]
    public void Vacation_usage_is_calculated_separately_for_each_calendar_year()
    {
        var employee = CreateEmployee(
            CreateLeave(1, new DateOnly(2025, 1, 6), new DateOnly(2025, 1, 7), LeaveStatus.Approved, true),
            CreateLeave(2, new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 7), LeaveStatus.Approved, true));

        Assert.Equal(2, employee.CalculateUsedVacationDays(2025));
        Assert.Equal(3, employee.CalculateUsedVacationDays(2026));
        Assert.Equal(18, employee.CalculateRemainingVacationDays(2025));
        Assert.Equal(17, employee.CalculateRemainingVacationDays(2026));
    }

    [Fact]
    public void Leave_crossing_year_boundary_is_allocated_to_each_year()
    {
        var employee = CreateEmployee(
            CreateLeave(
                1,
                new DateOnly(2025, 12, 30),
                new DateOnly(2026, 1, 2),
                LeaveStatus.Approved,
                true));

        Assert.Equal(2, employee.CalculateUsedVacationDays(2025));
        Assert.Equal(2, employee.CalculateUsedVacationDays(2026));
        Assert.Equal(4, employee.LeaveRequests[0].WorkingDaysCount);
    }

    [Fact]
    public void Crossing_year_request_uses_each_years_remaining_balance()
    {
        var employee = CreateEmployee(
            CreateLeave(
                1,
                new DateOnly(2025, 1, 6),
                new DateOnly(2025, 1, 6),
                LeaveStatus.Approved,
                true),
            CreateLeave(
                2,
                new DateOnly(2026, 1, 5),
                new DateOnly(2026, 1, 5),
                LeaveStatus.Approved,
                true));
        employee.TotalVacationDays = 2;

        Assert.True(employee.HasSufficientVacationBalance(
            new DateOnly(2025, 12, 31),
            new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public void Personal_overlap_ignores_rejected_requests()
    {
        var employee = CreateEmployee(
            CreateLeave(1, new DateOnly(2026, 7, 6), new DateOnly(2026, 7, 8), LeaveStatus.Pending, true),
            CreateLeave(2, new DateOnly(2026, 7, 6), new DateOnly(2026, 7, 8), LeaveStatus.Rejected, true));

        Assert.True(employee.HasPersonalLeaveOverlap(
            new DateOnly(2026, 7, 7),
            new DateOnly(2026, 7, 9)));
        Assert.False(employee.HasPersonalLeaveOverlap(
            new DateOnly(2026, 7, 9),
            new DateOnly(2026, 7, 10)));
    }

    [Fact]
    public void Insufficient_balance_is_rejected_for_requested_working_days()
    {
        var employee = new Employee
        {
            TotalVacationDays = 2,
            LeaveRequests =
            [
                CreateLeave(
                    1,
                    new DateOnly(2026, 1, 5),
                    new DateOnly(2026, 1, 5),
                    LeaveStatus.Approved,
                    true)
            ]
        };

        Assert.False(employee.HasSufficientVacationBalance(
            new DateOnly(2026, 3, 2),
            new DateOnly(2026, 3, 3)));
        Assert.True(employee.HasSufficientVacationBalance(
            new DateOnly(2026, 3, 2),
            new DateOnly(2026, 3, 2)));
    }

    [Fact]
    public async Task Concurrent_department_approval_checks_detect_each_other_as_conflicts()
    {
        var startDate = new DateOnly(2026, 8, 3);
        var endDate = new DateOnly(2026, 8, 5);
        var firstEmployee = CreateEmployee(
            CreateLeave(1, startDate, endDate, LeaveStatus.Pending, true));
        var secondEmployee = CreateEmployee(
            CreateLeave(2, startDate, endDate, LeaveStatus.Pending, true));
        var department = new Department
        {
            Employees = [firstEmployee, secondEmployee]
        };

        var conflictChecks = await Task.WhenAll(
            Task.Run(() => department.HasOverlappingLeave(startDate, endDate, 1)),
            Task.Run(() => department.HasOverlappingLeave(startDate, endDate, 2)));

        Assert.All(conflictChecks, Assert.True);
    }

    private static Employee CreateEmployee(params LeaveRequest[] requests)
    {
        var employee = new Employee { LeaveRequests = requests.ToList() };
        foreach (var request in requests)
        {
            request.Employee = employee;
        }

        return employee;
    }

    private static LeaveRequest CreateLeave(
        int id,
        DateOnly start,
        DateOnly end,
        LeaveStatus status,
        bool deductsFromVacation)
    {
        return new LeaveRequest
        {
            Id = id,
            StartDate = start,
            EndDate = end,
            WorkingDaysCount = LeaveRequest.CalculateWorkingDays(start, end),
            Status = status,
            LeaveType = new LeaveType { DeductsFromVacation = deductsFromVacation }
        };
    }

    private static WorkLog CreateWorkLog(int id, DateOnly date, int startHour, int endHour)
    {
        return new WorkLog
        {
            Id = id,
            Date = date,
            StartTime = new TimeOnly(startHour, 0),
            EndTime = new TimeOnly(endHour, 0)
        };
    }
}
