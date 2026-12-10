using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SkillPledgeVFBJ1.ViewModels;

public class LeaveRequestFormViewModel
{
    [Required]
    public DateOnly? StartDate { get; set; }

    [Required]
    public DateOnly? EndDate { get; set; }

    [Required]
    public int? LeaveTypeId { get; set; }

    [StringLength(300)]
    public string? Reason { get; set; }

    public List<SelectListItem> LeaveTypes { get; set; } = [];
}
