using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace SkillPledgeVFBJ1.Models;

public class WorkLog : IValidatableObject
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    [ValidateNever]
    public Employee Employee { get; set; } = null!;

    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    [Range(0, int.MaxValue)]
    public int BreakDurationMinutes { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public double CalculateShiftDurationHours()
    {
        return EndTime > StartTime
            ? (EndTime - StartTime).TotalHours
            : 0;
    }

    public double CalculateDurationHours()
    {
        return Math.Max(0, CalculateShiftDurationHours() - BreakDurationMinutes / 60.0);
    }

    public double CalculateOvertimeHours() =>
        CalculateOvertimeHours(WorkPulseRules.StandardDailyHours);

    public double CalculateOvertimeHours(double standardDailyHours)
    {
        if (!double.IsFinite(standardDailyHours) || standardDailyHours <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(standardDailyHours),
                "Standard daily working hours must be a positive finite number.");
        }

        var dailyLogs = Employee?.WorkLogs
            .Where(workLog => workLog.Date == Date)
            .ToList() ?? [];
        if (!dailyLogs.Any(workLog =>
                ReferenceEquals(workLog, this) ||
                (Id != 0 && workLog.Id == Id)))
        {
            dailyLogs.Add(this);
        }

        return Math.Max(
            0,
            dailyLogs.Sum(workLog => workLog.CalculateDurationHours()) - standardDailyHours);
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EndTime <= StartTime)
        {
            yield return new ValidationResult(
                "End time must be strictly after start time.",
                [nameof(EndTime)]);
        }
        else if (BreakDurationMinutes > (EndTime - StartTime).TotalMinutes)
        {
            yield return new ValidationResult(
                "Break duration cannot exceed the recorded shift duration.",
                [nameof(BreakDurationMinutes)]);
        }
    }
}
