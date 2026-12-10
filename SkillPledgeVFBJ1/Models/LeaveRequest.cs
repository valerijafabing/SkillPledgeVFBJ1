using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.Models;

public class LeaveRequest
{
    public int Id { get; set; }

    public int EmployeeProfileId { get; set; }

    public EmployeeProfile EmployeeProfile { get; set; } = null!;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public int WorkingDaysCount { get; set; }

    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;

    public string? ReviewedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
