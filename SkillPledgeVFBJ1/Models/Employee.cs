using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace SkillPledgeVFBJ1.Models;

public class Employee
{
    private string _oib = string.Empty;

    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    [ValidateNever]
    public IdentityUser User { get; set; } = null!;

    [Required]
    [StringLength(60)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(60)]
    public string LastName { get; set; } = string.Empty;

    [Required]
    [RegularExpression("^[0-9]{11}$", ErrorMessage = "OIB must contain exactly 11 digits.")]
    public string OIB
    {
        get => _oib;
        set => _oib = value?.Trim() ?? string.Empty;
    }

    public int TeamSize { get; set; }

    [Range(20, int.MaxValue)]
    public int TotalVacationDays { get; set; } = 20;

    public int DepartmentId { get; set; }

    [ValidateNever]
    public Department Department { get; set; } = null!;

    [ValidateNever]
    public List<WorkLog> WorkLogs { get; set; } = [];

    [ValidateNever]
    public List<LeaveRequest> LeaveRequests { get; set; } = [];

    [ValidateNever]
    public ActiveShift? ActiveShift { get; set; }

    public int CalculateAnnualVacationEntitlement(int year)
    {
        ValidateYear(year);
        return TotalVacationDays;
    }

    public int CalculateUsedVacationDays(int year)
    {
        ValidateYear(year);
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = year == 9999 ? DateOnly.MaxValue : new DateOnly(year, 12, 31);

        return LeaveRequests
            .Where(request =>
                request.Status == LeaveStatus.Approved &&
                request.LeaveType?.DeductsFromVacation == true &&
                request.StartDate <= yearEnd &&
                request.EndDate >= yearStart)
            .Sum(request => LeaveRequest.CalculateWorkingDays(
                request.StartDate < yearStart ? yearStart : request.StartDate,
                request.EndDate > yearEnd ? yearEnd : request.EndDate));
    }

    public int CalculateRemainingVacationDays(int year)
    {
        return CalculateAnnualVacationEntitlement(year) - CalculateUsedVacationDays(year);
    }

    public int CalculateRemainingVacationDays() => CalculateRemainingVacationDays(DateTime.Today.Year);

    public bool HasSufficientVacationBalance(DateOnly startDate, DateOnly endDate)
    {
        if (endDate < startDate)
        {
            return false;
        }

        for (var year = startDate.Year; year <= endDate.Year; year++)
        {
            var yearStart = new DateOnly(year, 1, 1);
            var yearEnd = year == 9999 ? DateOnly.MaxValue : new DateOnly(year, 12, 31);
            var daysInYear = LeaveRequest.CalculateWorkingDays(
                startDate > yearStart ? startDate : yearStart,
                endDate < yearEnd ? endDate : yearEnd);

            if (daysInYear > CalculateRemainingVacationDays(year))
            {
                return false;
            }
        }

        return true;
    }

    public double CalculateTotalWorkedHours()
    {
        return WorkLogs.Sum(workLog => workLog.CalculateDurationHours());
    }

    public double CalculateTotalOvertimeHours()
    {
        return WorkLogs
            .GroupBy(workLog => workLog.Date)
            .Sum(day => Math.Max(
                0,
                day.Sum(workLog => workLog.CalculateDurationHours()) -
                WorkPulseRules.StandardDailyHours));
    }

    public double CalculateTotalOvertimeHours(DateOnly startDate, DateOnly endDate)
    {
        return WorkLogs
            .Where(workLog => workLog.Date >= startDate && workLog.Date <= endDate)
            .GroupBy(workLog => workLog.Date)
            .Sum(day => Math.Max(
                0,
                day.Sum(workLog => workLog.CalculateDurationHours()) -
                WorkPulseRules.StandardDailyHours));
    }

    public double CalculateTotalRegularHours() =>
        CalculateTotalWorkedHours() - CalculateTotalOvertimeHours();

    public IReadOnlyDictionary<WorkLog, WorkLogHourBreakdown> CalculateWorkLogHourBreakdowns()
    {
        var breakdowns = new Dictionary<WorkLog, WorkLogHourBreakdown>();
        foreach (var day in WorkLogs.GroupBy(workLog => workLog.Date))
        {
            var remainingRegularHours = WorkPulseRules.StandardDailyHours;
            foreach (var workLog in day
                         .OrderBy(workLog => workLog.StartTime)
                         .ThenBy(workLog => workLog.Id))
            {
                var workedHours = workLog.CalculateDurationHours();
                var regularHours = Math.Min(workedHours, remainingRegularHours);
                var overtimeHours = workedHours - regularHours;
                breakdowns.Add(
                    workLog,
                    new WorkLogHourBreakdown(regularHours, overtimeHours));
                remainingRegularHours -= regularHours;
            }
        }

        return breakdowns;
    }

    private static void ValidateYear(int year)
    {
        if (year is < 1 or > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }
    }
}

public readonly record struct WorkLogHourBreakdown(double RegularHours, double OvertimeHours);
