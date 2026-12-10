using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.Models;

public class WorkLog
{
    public int Id { get; set; }

    public int EmployeeProfileId { get; set; }

    public EmployeeProfile EmployeeProfile { get; set; } = null!;

    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
