namespace SkillPledgeVFBJ1.Models;

public class ActiveShift
{
    public int EmployeeId { get; set; }

    public Employee Employee { get; set; } = null!;

    public DateTimeOffset StartedAtUtc { get; set; }

    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();
}
