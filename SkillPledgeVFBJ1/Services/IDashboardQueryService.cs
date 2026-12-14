using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public interface IDashboardQueryService
{
    Task<DashboardViewModel?> GetEmployeeDashboardAsync(
        int employeeId,
        CancellationToken cancellationToken = default);

    Task<YourYearViewModel?> GetEmployeeYearSummaryAsync(
        int employeeId,
        int year,
        CancellationToken cancellationToken = default);

    Task<ManagerDashboardViewModel?> GetManagerHomeAsync(
        int managerEmployeeId,
        int departmentId,
        CancellationToken cancellationToken = default);
}
