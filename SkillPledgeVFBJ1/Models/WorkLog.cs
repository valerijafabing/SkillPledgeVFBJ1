using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace SkillPledgeVFBJ1.Models;

public class WorkLog
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    [ValidateNever]
    public Employee Employee { get; set; } = null!;

    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public double CalculateDurationHours()
    {
        return EndTime > StartTime
            ? (EndTime - StartTime).TotalHours
            : 0;
    }

    public double CalculateOvertimeHours(double standardDailyHours = 8.0)
    {
        return Math.Max(0, CalculateDurationHours() - standardDailyHours);
    }
}
