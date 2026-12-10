using System.ComponentModel.DataAnnotations;

namespace SkillPledgeVFBJ1.Models;

public class Department
{
    public int Id { get; set; }

    [Required]
    [StringLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(10)]
    public string Code { get; set; } = string.Empty;

    public List<Employee> Employees { get; set; } = [];

    public bool HasOverlappingLeave(
        DateOnly startDate,
        DateOnly endDate,
        int? excludeRequestId = null)
    {
        return Employees
            .SelectMany(employee => employee.LeaveRequests)
            .Any(request =>
                request.Id != excludeRequestId &&
                request.Status is LeaveStatus.Pending or LeaveStatus.Approved &&
                startDate <= request.EndDate &&
                endDate >= request.StartDate);
    }
}
