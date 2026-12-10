using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.ViewModels;

public class WorkLogFormViewModel
{
    public int Id { get; set; }

    [Required]
    public DateOnly? Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required]
    public TimeOnly? StartTime { get; set; }

    [Required]
    public TimeOnly? EndTime { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }
}
