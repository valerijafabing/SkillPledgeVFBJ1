using SkillPledgeVFBJ1.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace SkillPledgeVFBJ1.Services;

public interface IEmployeeService
{
    Task<EmployeeDirectoryViewModel> GetDirectoryAsync(
        int departmentId,
        string? search,
        string? sort,
        int page,
        CancellationToken cancellationToken = default);

    Task<EmployeeProvisioningResult> ProvisionAsync(
        CreateEmployeeViewModel model,
        int departmentId,
        CancellationToken cancellationToken = default);
}

public enum EmployeeProvisioningStatus
{
    Succeeded,
    EmailAlreadyExists,
    OibAlreadyExists,
    IdentityOperationFailed
}

public sealed record EmployeeProvisioningResult(
    EmployeeProvisioningStatus Status,
    EmployeeProvisionedViewModel? ProvisionedEmployee = null,
    IReadOnlyList<string>? Errors = null);
