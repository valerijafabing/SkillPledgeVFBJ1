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
            .OrderByDescending(request =>
                isManager && request.Status == LeaveStatus.Pending)
            .ThenByDescending(request => request.CreatedAt)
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

    public async Task<LeavePlannerPreviewViewModel> PreviewAsync(
        int employeeId,
        int? leaveTypeId,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken cancellationToken = default)
    {
        var messages = new List<string>();
        if (!startDate.HasValue || !endDate.HasValue)
        {
            messages.Add("Select both dates to preview your leave request.");
            return new LeavePlannerPreviewViewModel
            {
                StartDate = startDate,
                EndDate = endDate,
                ValidationMessages = messages
            };
        }

        var dateStatus = ValidateRequestDates(startDate.Value, endDate.Value);
        if (dateStatus != LeaveRequestOperationStatus.Succeeded)
        {
            messages.Add(GetValidationMessage(dateStatus));
            return new LeavePlannerPreviewViewModel
            {
                StartDate = startDate,
                EndDate = endDate,
                WorkingDays = dateStatus == LeaveRequestOperationStatus.NoWorkingDays
                    ? 0
                    : LeaveRequest.CalculateWorkingDays(startDate.Value, endDate.Value),
                BalanceYear = startDate.Value.Year,
                ValidationMessages = messages
            };
        }

        var leaveType = leaveTypeId.HasValue
            ? await context.LeaveTypes
                .AsNoTracking()
                .SingleOrDefaultAsync(type => type.Id == leaveTypeId.Value, cancellationToken)
            : null;
        if (leaveType is null)
        {
            messages.Add("Select a valid leave type.");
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
            messages.Add("Your employee profile could not be found.");
            return new LeavePlannerPreviewViewModel
            {
                StartDate = startDate,
                EndDate = endDate,
                WorkingDays = LeaveRequest.CalculateWorkingDays(startDate.Value, endDate.Value),
                BalanceYear = startDate.Value.Year,
                ValidationMessages = messages
            };
        }

        var hasDepartmentConflict = await HasDepartmentOverlapAsync(
            employee.DepartmentId,
            startDate.Value,
            endDate.Value,
            excludeEmployeeId: employeeId,
            excludeRequestId: null,
            cancellationToken);
        var currentBalance = employee.CalculateRemainingVacationDays(startDate.Value.Year);
        var workingDaysInBalanceYear = CountWorkingDaysInYear(
            startDate.Value,
            endDate.Value,
            startDate.Value.Year);
        var estimatedRemainingBalance = currentBalance -
            (leaveType?.DeductsFromVacation == true ? workingDaysInBalanceYear : 0);

        var validationStatus = leaveType is null
            ? LeaveRequestOperationStatus.InvalidLeaveType
            : ValidateRequest(
                employee,
                leaveType,
                startDate.Value,
                endDate.Value,
                hasDepartmentConflict,
                excludeRequestId: null);
        if (validationStatus != LeaveRequestOperationStatus.Succeeded &&
            !messages.Contains(GetValidationMessage(validationStatus), StringComparer.Ordinal))
        {
            messages.Add(GetValidationMessage(validationStatus));
        }

        return new LeavePlannerPreviewViewModel
        {
            StartDate = startDate,
            EndDate = endDate,
            WorkingDays = LeaveRequest.CalculateWorkingDays(startDate.Value, endDate.Value),
            BalanceYear = startDate.Value.Year,
            CurrentAnnualLeaveBalance = currentBalance,
            EstimatedRemainingBalance = estimatedRemainingBalance,
            HasDepartmentConflict = hasDepartmentConflict,
            IsValid = validationStatus == LeaveRequestOperationStatus.Succeeded,
            ValidationMessages = messages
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

        var departmentOverlap = await HasDepartmentOverlapAsync(
            departmentId.Value,
            startDate,
            endDate,
            excludeEmployeeId: employeeId,
            excludeRequestId: null,
            cancellationToken: cancellationToken);
        var validationStatus = ValidateRequest(
            employee,
            leaveType,
            startDate,
            endDate,
            departmentOverlap,
            excludeRequestId: null);
        if (validationStatus != LeaveRequestOperationStatus.Succeeded)
        {
            if (validationStatus == LeaveRequestOperationStatus.DepartmentOverlap)
            {
                await NotifyDepartmentManagersAsync(
                    departmentId.Value,
                    NotificationType.DepartmentStaffingConflict,
                    $"{employee.FirstName} {employee.LastName} requested leave from {startDate:MMM d, yyyy} to {endDate:MMM d, yyyy}, overlapping existing department leave.",
                    "department-calendar",
                    cancellationToken);
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return Result(validationStatus);
        }

        var newRequest = new LeaveRequest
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
        };
        context.LeaveRequests.Add(newRequest);
        await context.SaveChangesAsync(cancellationToken);
        await NotifyDepartmentManagersAsync(
            departmentId.Value,
            NotificationType.NewLeaveRequest,
            $"{employee.FirstName} {employee.LastName} submitted a leave request from {startDate:MMM d, yyyy} to {endDate:MMM d, yyyy}.",
            $"leave-request:{newRequest.Id}",
            cancellationToken);
        if (!leaveType.RequiresApproval)
        {
            context.Notifications.Add(new Notification
            {
                RecipientUserId = requesterUserId,
                NotificationType = NotificationType.LeaveApproved,
                Message = $"Your leave request from {startDate:MMM d, yyyy} to {endDate:MMM d, yyyy} was approved.",
                RelatedEntityRef = $"leave-request:{newRequest.Id}",
                CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
            });
        }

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

        var workingDaysCount = LeaveRequest.CalculateWorkingDays(
            request.StartDate,
            request.EndDate);
        var departmentOverlap = await HasDepartmentOverlapAsync(
            departmentId,
            request.StartDate,
            request.EndDate,
            excludeEmployeeId: request.EmployeeId,
            excludeRequestId: request.Id,
            cancellationToken: cancellationToken);
        var validationStatus = ValidateRequest(
            request.Employee,
            request.LeaveType,
            request.StartDate,
            request.EndDate,
            departmentOverlap,
            request.Id,
            allowPastStartDate: true);
        if (validationStatus != LeaveRequestOperationStatus.Succeeded)
        {
            if (validationStatus == LeaveRequestOperationStatus.DepartmentOverlap)
            {
                await NotifyDepartmentManagersAsync(
                    departmentId,
                    NotificationType.DepartmentStaffingConflict,
                    $"{request.Employee.FirstName} {request.Employee.LastName} has a leave request from {request.StartDate:MMM d, yyyy} to {request.EndDate:MMM d, yyyy} that overlaps existing department leave.",
                    "department-calendar",
                    cancellationToken);
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return Result(validationStatus);
        }

        request.Status = LeaveStatus.Approved;
        request.ReviewedByUserId = reviewerUserId;
        request.ReviewedAt = timeProvider.GetUtcNow().UtcDateTime;
        request.WorkingDaysCount = workingDaysCount;
        context.Notifications.Add(new Notification
        {
            RecipientUserId = request.Employee.UserId,
            NotificationType = NotificationType.LeaveApproved,
            Message = $"Your leave request from {request.StartDate:MMM d, yyyy} to {request.EndDate:MMM d, yyyy} was approved.",
            RelatedEntityRef = $"leave-request:{request.Id}",
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        });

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
        context.Notifications.Add(new Notification
        {
            RecipientUserId = request.Employee.UserId,
            NotificationType = NotificationType.LeaveRejected,
            Message = $"Your leave request from {request.StartDate:MMM d, yyyy} to {request.EndDate:MMM d, yyyy} was rejected.",
            RelatedEntityRef = $"leave-request:{request.Id}",
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        });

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
            .Include(leaveRequest => leaveRequest.Employee)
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
        context.Notifications.Add(new Notification
        {
            RecipientUserId = request.Employee.UserId,
            NotificationType = NotificationType.LeaveWithdrawn,
            Message = $"Your leave request from {request.StartDate:MMM d, yyyy} to {request.EndDate:MMM d, yyyy} was withdrawn.",
            RelatedEntityRef = "leave-request-list",
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        });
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

    private async Task NotifyDepartmentManagersAsync(
        int departmentId,
        NotificationType notificationType,
        string message,
        string relatedEntityRef,
        CancellationToken cancellationToken)
    {
        var managerRoleId = await context.Roles
            .AsNoTracking()
            .Where(role => role.NormalizedName == "MANAGER")
            .Select(role => role.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (managerRoleId is null)
        {
            return;
        }

        var managerUserIds = await context.UserRoles
            .AsNoTracking()
            .Where(userRole => userRole.RoleId == managerRoleId)
            .Join(
                context.Employees
                    .AsNoTracking()
                    .Where(employee => employee.DepartmentId == departmentId),
                userRole => userRole.UserId,
                employee => employee.UserId,
                (userRole, _) => userRole.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var createdAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        context.Notifications.AddRange(managerUserIds.Select(userId => new Notification
        {
            RecipientUserId = userId,
            NotificationType = notificationType,
            Message = message,
            RelatedEntityRef = relatedEntityRef,
            CreatedAtUtc = createdAtUtc
        }));
    }

    private LeaveRequestOperationStatus ValidateRequest(
        Employee employee,
        LeaveType leaveType,
        DateOnly startDate,
        DateOnly endDate,
        bool hasDepartmentOverlap,
        int? excludeRequestId,
        bool allowPastStartDate = false)
    {
        var dateStatus = ValidateRequestDates(startDate, endDate, allowPastStartDate);
        if (dateStatus != LeaveRequestOperationStatus.Succeeded)
        {
            return dateStatus;
        }

        if (employee.HasPersonalLeaveOverlap(startDate, endDate, excludeRequestId))
        {
            return LeaveRequestOperationStatus.PersonalOverlap;
        }

        if (hasDepartmentOverlap)
        {
            return LeaveRequestOperationStatus.DepartmentOverlap;
        }

        if (leaveType.DeductsFromVacation &&
            !employee.HasSufficientVacationBalance(startDate, endDate))
        {
            return LeaveRequestOperationStatus.InsufficientVacationBalance;
        }

        return LeaveRequestOperationStatus.Succeeded;
    }

    private LeaveRequestOperationStatus ValidateRequestDates(
        DateOnly startDate,
        DateOnly endDate,
        bool allowPastStartDate = false)
    {
        if (endDate < startDate)
        {
            return LeaveRequestOperationStatus.InvalidDateRange;
        }

        if (!allowPastStartDate &&
            startDate < DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
        {
            return LeaveRequestOperationStatus.StartDateInPast;
        }

        return LeaveRequest.CalculateWorkingDays(startDate, endDate) == 0
            ? LeaveRequestOperationStatus.NoWorkingDays
            : LeaveRequestOperationStatus.Succeeded;
    }

    private static int CountWorkingDaysInYear(DateOnly startDate, DateOnly endDate, int year)
    {
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = year == 9999 ? DateOnly.MaxValue : new DateOnly(year, 12, 31);
        var clippedStart = startDate > yearStart ? startDate : yearStart;
        var clippedEnd = endDate < yearEnd ? endDate : yearEnd;
        return LeaveRequest.CalculateWorkingDays(clippedStart, clippedEnd);
    }

    private static string GetValidationMessage(LeaveRequestOperationStatus status) =>
        status switch
        {
            LeaveRequestOperationStatus.InvalidDateRange =>
                "End date cannot be earlier than start date.",
            LeaveRequestOperationStatus.StartDateInPast =>
                "Leave start date cannot be in the past.",
            LeaveRequestOperationStatus.NoWorkingDays =>
                "Selected dates contain no working days (weekend only).",
            LeaveRequestOperationStatus.PersonalOverlap =>
                "You already have a pending or approved leave request for these dates.",
            LeaveRequestOperationStatus.DepartmentOverlap =>
                "Someone in your department already has overlapping pending or approved leave.",
            LeaveRequestOperationStatus.InsufficientVacationBalance =>
                "Insufficient annual leave balance for one or more calendar years in this request.",
            LeaveRequestOperationStatus.InvalidLeaveType =>
                "Select a valid leave type.",
            _ => "The leave request could not be submitted. Please try again."
        };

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
