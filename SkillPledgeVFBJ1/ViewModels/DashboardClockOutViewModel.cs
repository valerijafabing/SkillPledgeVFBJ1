using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.ViewModels;

public class DashboardClockOutViewModel
{
    [Range(0, int.MaxValue)]
    [Display(Name = "Break duration (minutes)")]
    public int BreakDurationMinutes { get; set; }
}
