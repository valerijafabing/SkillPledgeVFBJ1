using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public interface IWorkLogService
{
    Task<ActiveShift?> GetActiveShiftAsync(int employeeId, CancellationToken cancellationToken = default);

    Task<ClockInResult> ClockInAsync(int employeeId, CancellationToken cancellationToken = default);

    Task<ClockOutResult> ClockOutAsync(
        int employeeId,
        int breakDurationMinutes,
        CancellationToken cancellationToken = default);

    Task<WorkLogOperationResult> CreateLogAsync(
        int employeeId,
        WorkLogFormViewModel model,
        CancellationToken cancellationToken = default);

    Task<WorkLogOperationResult> UpdateLogAsync(
        int workLogId,
        int departmentId,
        WorkLogFormViewModel model,
        CancellationToken cancellationToken = default);

    Task<WorkLogOperationResult> DeleteLogAsync(
        int workLogId,
        int employeeId,
        CancellationToken cancellationToken = default);
}

public enum ClockInResult
{
    Started,
    AlreadyActive
}

public enum ClockOutResult
{
    Saved,
    SavedWithDurationCap,
    NoActiveShift,
    TooShort,
    InvalidLocalTimeRange,
    BreakExceedsDuration,
    OverlapsExistingWorkLog,
    SaveFailed
}

public enum WorkLogOperationStatus
{
    Succeeded,
    NotFound,
    InvalidTimeRange,
    BreakExceedsDuration,
    OverlapsExistingWorkLog
}

public sealed record WorkLogOperationResult(
    WorkLogOperationStatus Status,
    int? EmployeeId = null);
