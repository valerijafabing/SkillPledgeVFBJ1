using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.ViewModels;

public class LeaveReviewViewModel
{
    [Required]
    public int Id { get; set; }

    [Required]
    [StringLength(300)]
    [Display(Name = "Rejection reason")]
    public string? RejectionReason { get; set; }
}
