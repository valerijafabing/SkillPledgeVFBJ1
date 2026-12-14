using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public sealed class WorkLogService(
    ApplicationDbContext context,
    TimeProvider timeProvider,
    ILogger<WorkLogService> logger) : IWorkLogService
{
    public async Task<WorkLogOperationResult> CreateLogAsync(
        int employeeId,
        WorkLogFormViewModel model,
        CancellationToken cancellationToken = default)
    {
        if (!TryReadShift(model, out var date, out var startTime, out var endTime, out var error))
        {
            return Result(error);
        }

        var employee = await context.Employees
            .Include(item => item.WorkLogs.Where(workLog => workLog.Date == date))
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return Result(WorkLogOperationStatus.NotFound);
        }

        if (employee.HasShiftOverlap(date, startTime, endTime))
        {
            return Result(WorkLogOperationStatus.OverlapsExistingWorkLog);
        }

        var workLog = new WorkLog
        {
            EmployeeId = employee.Id,
            Employee = employee,
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            BreakDurationMinutes = model.BreakDurationMinutes,
            Note = model.Note
        };
        if (!IsValid(workLog, out var validationStatus))
        {
            return Result(validationStatus);
        }

        context.WorkLogs.Add(workLog);
        await context.SaveChangesAsync(cancellationToken);
        return new WorkLogOperationResult(WorkLogOperationStatus.Succeeded, employee.Id);
    }

    public async Task<WorkLogOperationResult> UpdateLogAsync(
        int workLogId,
        int departmentId,
        WorkLogFormViewModel model,
        CancellationToken cancellationToken = default)
    {
        var workLog = await context.WorkLogs
            .Include(item => item.Employee)
            .SingleOrDefaultAsync(
                item =>
                    item.Id == workLogId &&
                    item.Employee.DepartmentId == departmentId,
                cancellationToken);
        if (workLog is null)
        {
            return Result(WorkLogOperationStatus.NotFound);
        }

        if (!TryReadShift(model, out var date, out var startTime, out var endTime, out var error))
        {
            return Result(error);
        }

        var existingWorkLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(item =>
                item.EmployeeId == workLog.EmployeeId &&
                item.Date == date &&
                item.Id != workLogId)
            .ToListAsync(cancellationToken);
        var employee = new Employee { WorkLogs = existingWorkLogs };
        if (employee.HasShiftOverlap(date, startTime, endTime, workLogId))
        {
            return Result(WorkLogOperationStatus.OverlapsExistingWorkLog);
        }

        workLog.Date = date;
        workLog.StartTime = startTime;
        workLog.EndTime = endTime;
        workLog.BreakDurationMinutes = model.BreakDurationMinutes;
        workLog.Note = model.Note;
        if (!IsValid(workLog, out var validationStatus))
        {
            return Result(validationStatus);
        }

        await context.SaveChangesAsync(cancellationToken);
        return new WorkLogOperationResult(
            WorkLogOperationStatus.Succeeded,
            workLog.EmployeeId);
    }

    public async Task<WorkLogOperationResult> DeleteLogAsync(
        int workLogId,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var workLog = await context.WorkLogs
            .SingleOrDefaultAsync(
                item => item.Id == workLogId && item.EmployeeId == employeeId,
                cancellationToken);
        if (workLog is null)
        {
            return Result(WorkLogOperationStatus.NotFound);
        }

        context.WorkLogs.Remove(workLog);
        await context.SaveChangesAsync(cancellationToken);
        return new WorkLogOperationResult(
            WorkLogOperationStatus.Succeeded,
            workLog.EmployeeId);
    }

    public Task<ActiveShift?> GetActiveShiftAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        return context.ActiveShifts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                activeShift => activeShift.EmployeeId == employeeId,
                cancellationToken);
    }

    public async Task<ClockInResult> ClockInAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (await context.ActiveShifts.AsNoTracking().AnyAsync(
                item => item.EmployeeId == employeeId,
                cancellationToken))
        {
            return ClockInResult.AlreadyActive;
        }

        var activeShift = new ActiveShift
        {
            EmployeeId = employeeId,
            StartedAtUtc = timeProvider.GetUtcNow()
        };
        context.ActiveShifts.Add(activeShift);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return ClockInResult.Started;
        }
        catch (DbUpdateException exception)
        {
            context.Entry(activeShift).State = EntityState.Detached;
            if (await context.ActiveShifts.AsNoTracking().AnyAsync(
                    item => item.EmployeeId == employeeId,
                    cancellationToken))
            {
                logger.LogInformation(
                    "Duplicate clock-in prevented for employee {EmployeeId}.",
                    employeeId);
                return ClockInResult.AlreadyActive;
            }

            logger.LogError(
                exception,
                "Could not persist an active shift for employee {EmployeeId}.",
                employeeId);
            throw;
        }
    }

    public async Task<ClockOutResult> ClockOutAsync(
        int employeeId,
        int breakDurationMinutes,
        CancellationToken cancellationToken = default)
    {
        if (breakDurationMinutes < 0)
        {
            return ClockOutResult.BreakExceedsDuration;
        }

        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        var activeShift = await context.ActiveShifts
            .SingleOrDefaultAsync(
                item => item.EmployeeId == employeeId,
                cancellationToken);
        if (activeShift is null)
        {
            return ClockOutResult.NoActiveShift;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var startedLocal = TimeZoneInfo.ConvertTime(
            activeShift.StartedAtUtc,
            timeProvider.LocalTimeZone);
        var endedLocal = TimeZoneInfo.ConvertTime(nowUtc, timeProvider.LocalTimeZone);
        var shiftDate = DateOnly.FromDateTime(startedLocal.DateTime);
        if (shiftDate != DateOnly.FromDateTime(endedLocal.DateTime))
        {
            return ClockOutResult.DifferentLocalDay;
        }

        var elapsed = nowUtc - activeShift.StartedAtUtc;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return ClockOutResult.TooShort;
        }

        var startTime = TimeOnly.FromDateTime(startedLocal.DateTime);
        var endTime = TimeOnly.FromDateTime(endedLocal.DateTime);
        if (endTime <= startTime)
        {
            return ClockOutResult.InvalidLocalTimeRange;
        }

        var recordedDuration = endTime - startTime;
        if (recordedDuration != elapsed)
        {
            return ClockOutResult.InvalidLocalTimeRange;
        }

        if (breakDurationMinutes > elapsed.TotalMinutes ||
            breakDurationMinutes > recordedDuration.TotalMinutes)
        {
            return ClockOutResult.BreakExceedsDuration;
        }

        var employee = await context.Employees
            .Include(item => item.WorkLogs.Where(workLog => workLog.Date == shiftDate))
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return ClockOutResult.NoActiveShift;
        }

        if (employee.HasShiftOverlap(shiftDate, startTime, endTime))
        {
            return ClockOutResult.OverlapsExistingWorkLog;
        }

        var workLog = new WorkLog
        {
            EmployeeId = employee.Id,
            Employee = employee,
            Date = shiftDate,
            StartTime = startTime,
            EndTime = endTime,
            BreakDurationMinutes = breakDurationMinutes
        };
        if (!Validator.TryValidateObject(
                workLog,
                new ValidationContext(workLog),
                [],
                validateAllProperties: true))
        {
            return ClockOutResult.BreakExceedsDuration;
        }

        context.ActiveShifts.Remove(activeShift);
        context.WorkLogs.Add(workLog);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return ClockOutResult.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            context.Entry(activeShift).State = EntityState.Detached;
            context.Entry(workLog).State = EntityState.Detached;
            return ClockOutResult.NoActiveShift;
        }
        catch (DbUpdateException exception)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            context.Entry(activeShift).State = EntityState.Detached;
            context.Entry(workLog).State = EntityState.Detached;
            logger.LogError(
                exception,
                "Could not save the clocked-out shift for employee {EmployeeId}.",
                employeeId);
            return ClockOutResult.SaveFailed;
        }
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        return context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(cancellationToken)
            : null;
    }

    private static bool TryReadShift(
        WorkLogFormViewModel model,
        out DateOnly date,
        out TimeOnly startTime,
        out TimeOnly endTime,
        out WorkLogOperationStatus status)
    {
        date = model.Date.GetValueOrDefault();
        startTime = model.StartTime.GetValueOrDefault();
        endTime = model.EndTime.GetValueOrDefault();
        status = WorkLogOperationStatus.InvalidTimeRange;
        if (!model.Date.HasValue ||
            !model.StartTime.HasValue ||
            !model.EndTime.HasValue ||
            endTime <= startTime)
        {
            return false;
        }

        status = model.BreakDurationMinutes < 0 ||
            model.BreakDurationMinutes > (endTime - startTime).TotalMinutes
            ? WorkLogOperationStatus.BreakExceedsDuration
            : WorkLogOperationStatus.Succeeded;
        return status == WorkLogOperationStatus.Succeeded;
    }

    private static bool IsValid(WorkLog workLog, out WorkLogOperationStatus status)
    {
        var validationResults = new List<ValidationResult>();
        if (Validator.TryValidateObject(
                workLog,
                new ValidationContext(workLog),
                validationResults,
                validateAllProperties: true))
        {
            status = WorkLogOperationStatus.Succeeded;
            return true;
        }

        status = validationResults.Any(result =>
            result.MemberNames.Contains(nameof(WorkLog.BreakDurationMinutes)))
            ? WorkLogOperationStatus.BreakExceedsDuration
            : WorkLogOperationStatus.InvalidTimeRange;
        return false;
    }

    private static WorkLogOperationResult Result(WorkLogOperationStatus status) => new(status);
}
