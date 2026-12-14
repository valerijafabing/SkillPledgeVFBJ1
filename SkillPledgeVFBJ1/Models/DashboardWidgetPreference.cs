using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.Models;

public class DashboardWidgetPreference
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required]
    [StringLength(60)]
    public string WidgetKey { get; set; } = string.Empty;

    public bool IsVisible { get; set; }

    public int SortOrder { get; set; }
}
