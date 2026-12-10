using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.Models;

public class LeaveType
{
    public int Id { get; set; }

    [Required]
    [StringLength(60)]
    public string Name { get; set; } = string.Empty;

    public bool DeductsFromVacation { get; set; }

    public bool RequiresApproval { get; set; } = true;

    public List<LeaveRequest> LeaveRequests { get; set; } = [];
}
