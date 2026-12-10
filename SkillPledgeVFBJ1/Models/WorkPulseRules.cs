namespace SkillPledgeVFBJ1.Models;

public static class WorkPulseRules
{
    public static double StandardDailyHours { get; private set; } = 8.0;

    public static void ConfigureStandardDailyHours(double standardDailyHours)
    {
        if (!double.IsFinite(standardDailyHours) || standardDailyHours <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(standardDailyHours),
                "Standard daily working hours must be a positive finite number.");
        }

        StandardDailyHours = standardDailyHours;
    }

    /// <summary>Checks whether this employee has a pending or approved leave request overlapping the date range.</summary>
    public static bool HasPersonalLeaveOverlap(
        this Employee emp,
        DateOnly start,
        DateOnly end,
        int? excludeRequestId = null)
    {
        return emp.LeaveRequests.Any(request =>
            request.Id != excludeRequestId &&
            (request.Status is LeaveStatus.Pending or LeaveStatus.Approved) &&
            start <= request.EndDate &&
            end >= request.StartDate);
    }

    /// <summary>Checks whether this employee has another work log overlapping the specified shift.</summary>
    public static bool HasShiftOverlap(
        this Employee emp,
        DateOnly date,
        TimeOnly start,
        TimeOnly end,
        int? excludeWorkLogId = null)
    {
        return emp.WorkLogs.Any(workLog =>
            workLog.Id != excludeWorkLogId &&
            workLog.Date == date &&
            start < workLog.EndTime &&
            end > workLog.StartTime);
    }

    /// <summary>Calculates this employee's remaining vacation as a percentage of the total allowance.</summary>
    public static double RemainingVacationPercent(this Employee emp, int year)
    {
        var entitlement = emp.CalculateAnnualVacationEntitlement(year);
        return entitlement <= 0
            ? 0
            : (double)emp.CalculateRemainingVacationDays(year) / entitlement * 100;
    }

    public static double RemainingVacationPercent(this Employee emp) =>
        emp.RemainingVacationPercent(DateTime.Today.Year);
}
