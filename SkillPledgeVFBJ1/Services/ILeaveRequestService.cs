using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public interface ILeaveRequestService
{
    Task<LeaveRequestListViewModel> GetRequestsAsync(
        int employeeId,
        int departmentId,
        bool isManager,
        int page,
        CancellationToken cancellationToken = default);

    Task<LeavePlannerPreviewViewModel> PreviewAsync(
        int employeeId,
        int? leaveTypeId,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken cancellationToken = default);

    Task<LeaveRequestOperationResult> CreateAsync(
        int employeeId,
        int leaveTypeId,
        DateOnly startDate,
        DateOnly endDate,
        string? reason,
        string requesterUserId,
        CancellationToken cancellationToken = default);

    Task<LeaveRequestOperationResult> ApproveAsync(
        int requestId,
        int departmentId,
        string reviewerUserId,
        CancellationToken cancellationToken = default);

    Task<LeaveRequestOperationResult> RejectAsync(
        int requestId,
        int departmentId,
        string reviewerUserId,
        string rejectionReason,
        CancellationToken cancellationToken = default);

    Task<LeaveRequestOperationResult> WithdrawAsync(
        int requestId,
        int employeeId,
        CancellationToken cancellationToken = default);
}

public enum LeaveRequestOperationStatus
{
    Succeeded,
    NotFound,
    SelfReview,
    InvalidLeaveType,
    InvalidDateRange,
    StartDateInPast,
    NoWorkingDays,
    PersonalOverlap,
    DepartmentOverlap,
    InsufficientVacationBalance,
    NotPending,
    DepartmentLockUnavailable
}

public sealed record LeaveRequestOperationResult(LeaveRequestOperationStatus Status);
