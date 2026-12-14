using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public interface IDashboardPreferenceService
{
    Task<DashboardPreferencesViewModel> GetPreferencesAsync(
        string userId,
        bool isManager,
        CancellationToken cancellationToken = default);

    Task<bool> SaveAsync(
        string userId,
        bool isManager,
        IReadOnlyList<DashboardWidgetPreferenceInputViewModel> widgets,
        CancellationToken cancellationToken = default);

    Task ResetAsync(
        string userId,
        bool isManager,
        CancellationToken cancellationToken = default);
}
