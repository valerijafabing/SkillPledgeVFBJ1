using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace SkillPledgeVFBJ1.Models;

public class LeaveRequest
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    [ValidateNever]
    public Employee Employee { get; set; } = null!;

    public int LeaveTypeId { get; set; }

    [ValidateNever]
    public LeaveType LeaveType { get; set; } = null!;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public int WorkingDaysCount { get; set; }

    [StringLength(300)]
    public string? Reason { get; set; }

    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;

    public string? ReviewedByUserId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    [StringLength(300)]
    public string? RejectionReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public static int CalculateWorkingDays(DateOnly start, DateOnly end)
    {
        if (end < start)
        {
            return 0;
        }

        var days = end.DayNumber - start.DayNumber + 1;
        var workingDays = days / 7 * 5;
        var remainingDays = days % 7;
        for (var offset = 0; offset < remainingDays; offset++)
        {
            var dayOfWeek = ((int)start.DayOfWeek + offset) % 7;
            if (dayOfWeek is not 0 and not 6)
            {
                workingDays++;
            }
        }

        return workingDays;
    }
}
