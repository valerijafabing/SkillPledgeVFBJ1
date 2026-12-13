using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public interface IDashboardQueryService
{
    Task<DashboardViewModel?> GetEmployeeDashboardAsync(
        int employeeId,
        CancellationToken cancellationToken = default);

    Task<HomeViewModel?> GetManagerHomeAsync(
        int departmentId,
        CancellationToken cancellationToken = default);
}
