using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace SkillPledgeVFBJ1.Models;

public class EmployeeProfile
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public IdentityUser User { get; set; } = null!;

    [Required]
    [StringLength(60)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(60)]
    public string LastName { get; set; } = string.Empty;

    [Required]
    [StringLength(11, MinimumLength = 11)]
    [RegularExpression("^[0-9]{11}$", ErrorMessage = "OIB must contain exactly 11 digits.")]
    public string OIB { get; set; } = string.Empty;

    [Required]
    [StringLength(80)]
    public string Department { get; set; } = string.Empty;

    public bool IsManager { get; set; }

    public int TeamSize { get; set; }

    [Range(20, int.MaxValue)]
    public int TotalLeaveDays { get; set; } = 20;

    public int UsedLeaveDays { get; set; }

    public List<WorkLog> WorkLogs { get; set; } = [];

    public List<LeaveRequest> LeaveRequests { get; set; } = [];
}
