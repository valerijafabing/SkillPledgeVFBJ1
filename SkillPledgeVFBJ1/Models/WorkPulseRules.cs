namespace SkillPledgeVFBJ1.Models;

public static class WorkPulseRules
{
    /// <summary>Checks whether this employee has a pending or approved leave request overlapping the date range.</summary>
    public static bool HasPersonalLeaveOverlap(this Employee emp, DateOnly start, DateOnly end)
    {
        return emp.LeaveRequests.Any(request =>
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
    public static double RemainingVacationPercent(this Employee emp)
    {
        return emp.TotalVacationDays <= 0
            ? 0
            : (double)emp.CalculateRemainingVacationDays() / emp.TotalVacationDays * 100;
    }
}
