using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace SkillPledgeVFBJ1.Models;

public class Employee
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    [ValidateNever]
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

    public bool IsManager { get; set; }

    public int TeamSize { get; set; }

    [Range(20, int.MaxValue)]
    public int TotalVacationDays { get; set; } = 20;

    public int DepartmentId { get; set; }

    [ValidateNever]
    public Department Department { get; set; } = null!;

    [ValidateNever]
    public List<WorkLog> WorkLogs { get; set; } = [];

    [ValidateNever]
    public List<LeaveRequest> LeaveRequests { get; set; } = [];

    public int CalculateRemainingVacationDays()
    {
        var usedVacationDays = LeaveRequests
            .Where(request =>
                request.Status == LeaveStatus.Approved &&
                request.LeaveType.DeductsFromVacation)
            .Sum(request => request.WorkingDaysCount);

        return TotalVacationDays - usedVacationDays;
    }

    public double CalculateTotalWorkedHours()
    {
        return WorkLogs.Sum(workLog => workLog.CalculateDurationHours());
    }

    public double CalculateTotalOvertimeHours()
    {
        return WorkLogs.Sum(workLog => workLog.CalculateOvertimeHours());
    }
}
