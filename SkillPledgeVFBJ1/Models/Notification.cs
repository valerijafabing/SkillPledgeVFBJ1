using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.Models;

public enum NotificationType
{
    LeaveApproved,
    LeaveRejected,
    LeaveWithdrawn,
    NewLeaveRequest,
    DepartmentStaffingConflict
}

public class Notification
{
    public int Id { get; set; }

    [Required]
    public string RecipientUserId { get; set; } = string.Empty;

    public NotificationType NotificationType { get; set; }

    [Required]
    [StringLength(300)]
    public string Message { get; set; } = string.Empty;

    [StringLength(100)]
    public string? RelatedEntityRef { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public bool IsRead { get; set; }
}
