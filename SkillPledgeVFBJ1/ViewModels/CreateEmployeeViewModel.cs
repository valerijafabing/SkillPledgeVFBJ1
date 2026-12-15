using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.ViewModels;

public class CreateEmployeeViewModel
{
    private string _oib = string.Empty;

    [Required]
    [StringLength(60)]
    [Display(Name = "First name")]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(60)]
    [Display(Name = "Last name")]
    public string LastName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [RegularExpression("^[0-9]{11}$", ErrorMessage = "OIB must contain exactly 11 digits.")]
    public string OIB
    {
        get => _oib;
        set => _oib = value?.Trim() ?? string.Empty;
    }

    [Range(20, 365)]
    [Display(Name = "Annual leave entitlement (days)")]
    public int TotalVacationDays { get; set; } = 20;

    [Range(1, int.MaxValue)]
    [Display(Name = "Department")]
    public int DepartmentId { get; set; }
}

public class EmployeeProvisionedViewModel
{
    public string Email { get; init; } = string.Empty;

    public string SetupUrl { get; init; } = string.Empty;
}
