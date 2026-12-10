using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.ViewModels;

public class LeaveRequestFormViewModel
{
    [Required]
    public DateOnly? StartDate { get; set; }

    [Required]
    public DateOnly? EndDate { get; set; }
}
