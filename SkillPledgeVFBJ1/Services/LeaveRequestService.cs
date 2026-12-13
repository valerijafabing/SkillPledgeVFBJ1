using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public sealed class LeaveRequestService(
    ApplicationDbContext context,
    TimeProvider timeProvider,
    ILogger<LeaveRequestService> logger) : ILeaveRequestService
{
    private const int RequestPageSize = 20;

    public async Task<LeaveRequestListViewModel> GetRequestsAsync(
        int employeeId,
        int departmentId,
        bool isManager,
        int page,
        CancellationToken cancellationToken = default)
    {
        var query = context.LeaveRequests
            .AsNoTracking()
            .AsQueryable();
        query = isManager
            ? query.Where(request => request.Employee.DepartmentId == departmentId)
            : query.Where(request => request.EmployeeId == employeeId);

        var totalCount = await query.CountAsync(cancellationToken);
        var pageCount = (int)Math.Ceiling(totalCount / (double)RequestPageSize);
        var selectedPage = pageCount == 0 ? 1 : Math.Clamp(page, 1, pageCount);
        var requests = await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Skip((selectedPage - 1) * RequestPageSize)
            .Take(RequestPageSize)
            .Select(request => new LeaveRequestListItemViewModel
            {
                Id = request.Id,
                EmployeeName = request.Employee.FirstName + " " + request.Employee.LastName,
                EmployeeUserId = request.Employee.UserId,
                LeaveTypeName = request.LeaveType.Name,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                WorkingDaysCount = request.WorkingDaysCount,
                Status = request.Status,
                ReviewedByUserId = request.ReviewedByUserId,
                ReviewedAt = request.ReviewedAt,
                Reason = request.Reason,
                RejectionReason = request.RejectionReason
            })
            .ToListAsync(cancellationToken);

        return new LeaveRequestListViewModel
        {
            Requests = requests,
            Page = selectedPage,
            PageCount = pageCount,
            TotalCount = totalCount
        };
    }

    public async Task<LeaveRequestOperationResult> CreateAsync(
        int employeeId,
        int leaveTypeId,
        DateOnly startDate,
        DateOnly endDate,
        string? reason,
        string requesterUserId,
        CancellationToken cancellationToken = default)
    {
        if (endDate < startDate)
        {
            return Result(LeaveRequestOperationStatus.InvalidDateRange);
        }

        if (startDate < DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
        {
            return Result(LeaveRequestOperationStatus.StartDateInPast);
        }

        var leaveType = await context.LeaveTypes
            .AsNoTracking()
            .SingleOrDefaultAsync(type => type.Id == leaveTypeId, cancellationToken);
        if (leaveType is null)
        {
            return Result(LeaveRequestOperationStatus.InvalidLeaveType);
        }

        var workingDaysCount = LeaveRequest.CalculateWorkingDays(startDate, endDate);
        if (workingDaysCount == 0)
        {
            return Result(LeaveRequestOperationStatus.NoWorkingDays);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var departmentId = await context.Employees
            .AsNoTracking()
            .Where(employee => employee.Id == employeeId)
            .Select(employee => (int?)employee.DepartmentId)
            .SingleOrDefaultAsync(cancellationToken);
        if (departmentId is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (!await AcquireDepartmentApprovalLockAsync(departmentId.Value, cancellationToken))
        {
            return Result(LeaveRequestOperationStatus.DepartmentLockUnavailable);
        }

        var employee = await context.Employees
            .AsNoTracking()
            .Include(item => item.LeaveRequests
                .Where(request =>
                    request.Status == LeaveStatus.Pending ||
                    request.Status == LeaveStatus.Approved))
                .ThenInclude(request => request.LeaveType)
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (employee.HasPersonalLeaveOverlap(startDate, endDate))
        {
            return Result(LeaveRequestOperationStatus.PersonalOverlap);
        }

        if (await HasDepartmentOverlapAsync(
                departmentId.Value,
                startDate,
                endDate,
                excludeEmployeeId: employeeId,
                excludeRequestId: null,
                cancellationToken: cancellationToken))
        {
            return Result(LeaveRequestOperationStatus.DepartmentOverlap);
        }

        if (leaveType.DeductsFromVacation &&
            !employee.HasSufficientVacationBalance(startDate, endDate))
        {
            return Result(LeaveRequestOperationStatus.InsufficientVacationBalance);
        }

        context.LeaveRequests.Add(new LeaveRequest
        {
            EmployeeId = employee.Id,
            LeaveTypeId = leaveType.Id,
            StartDate = startDate,
            EndDate = endDate,
            WorkingDaysCount = workingDaysCount,
            Reason = reason,
            Status = leaveType.RequiresApproval ? LeaveStatus.Pending : LeaveStatus.Approved,
            ReviewedByUserId = leaveType.RequiresApproval ? null : requesterUserId,
            ReviewedAt = leaveType.RequiresApproval ? null : timeProvider.GetUtcNow().UtcDateTime
        });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result(LeaveRequestOperationStatus.Succeeded);
    }

    public async Task<LeaveRequestOperationResult> ApproveAsync(
        int requestId,
        int departmentId,
        string reviewerUserId,
        CancellationToken cancellationToken = default)
    {
        var requestDetails = await context.LeaveRequests
            .AsNoTracking()
            .Where(
                leaveRequest =>
                    leaveRequest.Id == requestId &&
                    leaveRequest.Employee.DepartmentId == departmentId)
            .Select(leaveRequest => new { EmployeeUserId = leaveRequest.Employee.UserId })
            .SingleOrDefaultAsync(
                cancellationToken);
        if (requestDetails is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (requestDetails.EmployeeUserId == reviewerUserId)
        {
            return Result(LeaveRequestOperationStatus.SelfReview);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        if (!await AcquireDepartmentApprovalLockAsync(departmentId, cancellationToken))
        {
            return Result(LeaveRequestOperationStatus.DepartmentLockUnavailable);
        }

        var request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.Employee)
                .ThenInclude(employee => employee.LeaveRequests)
                    .ThenInclude(existingRequest => existingRequest.LeaveType)
            .Include(leaveRequest => leaveRequest.LeaveType)
            .SingleOrDefaultAsync(
                leaveRequest =>
                    leaveRequest.Id == requestId &&
                    leaveRequest.Employee.DepartmentId == departmentId,
                cancellationToken);
        if (request is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (request.Status != LeaveStatus.Pending)
        {
            return Result(LeaveRequestOperationStatus.NotPending);
        }

        if (request.StartDate < DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
        {
            return Result(LeaveRequestOperationStatus.StartDateInPast);
        }

        var workingDaysCount = LeaveRequest.CalculateWorkingDays(
            request.StartDate,
            request.EndDate);
        if (workingDaysCount == 0)
        {
            return Result(LeaveRequestOperationStatus.NoWorkingDays);
        }

        if (request.Employee.HasPersonalLeaveOverlap(
                request.StartDate,
                request.EndDate,
                request.Id))
        {
            return Result(LeaveRequestOperationStatus.PersonalOverlap);
        }

        if (await HasDepartmentOverlapAsync(
                departmentId,
                request.StartDate,
                request.EndDate,
                excludeEmployeeId: request.EmployeeId,
                excludeRequestId: request.Id,
                cancellationToken: cancellationToken))
        {
            return Result(LeaveRequestOperationStatus.DepartmentOverlap);
        }

        if (request.LeaveType.DeductsFromVacation &&
            !request.Employee.HasSufficientVacationBalance(
                request.StartDate,
                request.EndDate))
        {
            return Result(LeaveRequestOperationStatus.InsufficientVacationBalance);
        }

        request.Status = LeaveStatus.Approved;
        request.ReviewedByUserId = reviewerUserId;
        request.ReviewedAt = timeProvider.GetUtcNow().UtcDateTime;
        request.WorkingDaysCount = workingDaysCount;

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result(LeaveRequestOperationStatus.Succeeded);
    }

    public async Task<LeaveRequestOperationResult> RejectAsync(
        int requestId,
        int departmentId,
        string reviewerUserId,
        string rejectionReason,
        CancellationToken cancellationToken = default)
    {
        var request = await context.LeaveRequests
            .AsNoTracking()
            .Include(leaveRequest => leaveRequest.Employee)
            .SingleOrDefaultAsync(
                leaveRequest =>
                    leaveRequest.Id == requestId &&
                    leaveRequest.Employee.DepartmentId == departmentId,
                cancellationToken);
        if (request is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (request.Employee.UserId == reviewerUserId)
        {
            return Result(LeaveRequestOperationStatus.SelfReview);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        if (!await AcquireDepartmentApprovalLockAsync(departmentId, cancellationToken))
        {
            return Result(LeaveRequestOperationStatus.DepartmentLockUnavailable);
        }

        request = await context.LeaveRequests
            .Include(leaveRequest => leaveRequest.Employee)
            .SingleOrDefaultAsync(
                leaveRequest =>
                    leaveRequest.Id == requestId &&
                    leaveRequest.Employee.DepartmentId == departmentId,
                cancellationToken);
        if (request is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (request.Status != LeaveStatus.Pending)
        {
            return Result(LeaveRequestOperationStatus.NotPending);
        }

        request.Status = LeaveStatus.Rejected;
        request.ReviewedByUserId = reviewerUserId;
        request.ReviewedAt = timeProvider.GetUtcNow().UtcDateTime;
        request.RejectionReason = rejectionReason.Trim();

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result(LeaveRequestOperationStatus.Succeeded);
    }

    public async Task<LeaveRequestOperationResult> WithdrawAsync(
        int requestId,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var request = await context.LeaveRequests
            .SingleOrDefaultAsync(
                leaveRequest =>
                    leaveRequest.Id == requestId &&
                    leaveRequest.EmployeeId == employeeId,
                cancellationToken);
        if (request is null)
        {
            return Result(LeaveRequestOperationStatus.NotFound);
        }

        if (request.Status != LeaveStatus.Pending)
        {
            return Result(LeaveRequestOperationStatus.NotPending);
        }

        context.LeaveRequests.Remove(request);
        await context.SaveChangesAsync(cancellationToken);
        return Result(LeaveRequestOperationStatus.Succeeded);
    }

    private async Task<bool> HasDepartmentOverlapAsync(
        int departmentId,
        DateOnly startDate,
        DateOnly endDate,
        int? excludeEmployeeId,
        int? excludeRequestId,
        CancellationToken cancellationToken)
    {
        return await context.LeaveRequests
            .AsNoTracking()
            .AnyAsync(request =>
                request.Employee.DepartmentId == departmentId &&
                (!excludeEmployeeId.HasValue ||
                 request.EmployeeId != excludeEmployeeId.Value) &&
                (!excludeRequestId.HasValue || request.Id != excludeRequestId.Value) &&
                (request.Status == LeaveStatus.Pending ||
                 request.Status == LeaveStatus.Approved) &&
                startDate <= request.EndDate &&
                endDate >= request.StartDate,
                cancellationToken);
    }

    private async Task<bool> AcquireDepartmentApprovalLockAsync(
        int departmentId,
        CancellationToken cancellationToken)
    {
        if (!context.Database.IsSqlServer())
        {
            throw new InvalidOperationException(
                "Leave approval serialization requires the configured SQL Server provider.");
        }

        var resourceName = $"WorkPulse.LeaveApproval.Department.{departmentId}";
        var connection = context.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = @resourceName,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;
            SELECT @lockResult;
            """;
        var resourceParameter = command.CreateParameter();
        resourceParameter.ParameterName = "@resourceName";
        resourceParameter.Value = resourceName;
        command.Parameters.Add(resourceParameter);
        var lockResult = Convert.ToInt32(
            await command.ExecuteScalarAsync(cancellationToken),
            CultureInfo.InvariantCulture);

        if (lockResult < 0)
        {
            logger.LogWarning(
                "Department leave lock was unavailable for department {DepartmentId}.",
                departmentId);
        }

        return lockResult >= 0;
    }

    private static LeaveRequestOperationResult Result(LeaveRequestOperationStatus status) => new(status);
}
