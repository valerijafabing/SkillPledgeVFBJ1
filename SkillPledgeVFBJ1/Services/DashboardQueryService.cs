using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public sealed class DashboardQueryService(
    ApplicationDbContext context,
    TimeProvider timeProvider) : IDashboardQueryService
{
    public async Task<DashboardViewModel?> GetEmployeeDashboardAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var employeeData = await context.Employees
            .AsNoTracking()
            .Where(employee => employee.Id == employeeId)
            .Select(employee => new
            {
                employee.FirstName,
                employee.LastName,
                employee.DepartmentId,
                DepartmentName = employee.Department.Name,
                employee.TotalVacationDays
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (employeeData is null)
        {
            return null;
        }

        var workLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog => workLog.EmployeeId == employeeId)
            .OrderByDescending(workLog => workLog.Date)
            .ThenByDescending(workLog => workLog.StartTime)
            .ToListAsync(cancellationToken);
        var leaveRequests = await context.LeaveRequests
            .AsNoTracking()
            .Include(request => request.LeaveType)
            .Where(request => request.EmployeeId == employeeId)
            .OrderByDescending(request => request.StartDate)
            .ToListAsync(cancellationToken);
        var overlapByRequestId = await context.LeaveRequests
            .AsNoTracking()
            .Where(request => request.EmployeeId == employeeId)
            .Select(request => new
            {
                request.Id,
                HasDepartmentOverlap = context.LeaveRequests.Any(otherRequest =>
                    otherRequest.Id != request.Id &&
                    otherRequest.Employee.DepartmentId == employeeData.DepartmentId &&
                    (otherRequest.Status == LeaveStatus.Pending ||
                     otherRequest.Status == LeaveStatus.Approved) &&
                    request.StartDate <= otherRequest.EndDate &&
                    request.EndDate >= otherRequest.StartDate)
            })
            .ToDictionaryAsync(request => request.Id, request => request.HasDepartmentOverlap, cancellationToken);
        var activeShift = await context.ActiveShifts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                shift => shift.EmployeeId == employeeId,
                cancellationToken);

        var domainEmployee = new Employee
        {
            TotalVacationDays = employeeData.TotalVacationDays,
            WorkLogs = workLogs,
            LeaveRequests = leaveRequests
        };
        var hourBreakdowns = domainEmployee.CalculateWorkLogHourBreakdowns();
        var year = timeProvider.GetLocalNow().Year;
        var annualEntitlement = domainEmployee.CalculateAnnualVacationEntitlement(year);
        var usedVacationDays = domainEmployee.CalculateUsedVacationDays(year);
        var remainingVacationDays = domainEmployee.CalculateRemainingVacationDays(year);
        var usedPercentage = annualEntitlement <= 0
            ? 0
            : Math.Clamp((double)usedVacationDays / annualEntitlement * 100, 0, 100);

        return new DashboardViewModel
        {
            Employee = new DashboardEmployeeViewModel
            {
                FirstName = employeeData.FirstName,
                LastName = employeeData.LastName,
                DepartmentName = employeeData.DepartmentName
            },
            WorkLogs = workLogs.Select(workLog => new DashboardWorkLogViewModel
            {
                Id = workLog.Id,
                Date = workLog.Date,
                StartTime = workLog.StartTime,
                EndTime = workLog.EndTime,
                BreakDurationMinutes = workLog.BreakDurationMinutes,
                DurationHours = workLog.CalculateDurationHours(),
                RegularHours = hourBreakdowns[workLog].RegularHours,
                OvertimeHours = hourBreakdowns[workLog].OvertimeHours
            }).ToList(),
            LeaveRequests = leaveRequests.Select(request => new DashboardLeaveRequestViewModel
            {
                Id = request.Id,
                LeaveTypeName = request.LeaveType.Name,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                WorkingDaysCount = request.WorkingDaysCount,
                Status = request.Status,
                RejectionReason = request.RejectionReason,
                HasDepartmentOverlap = overlapByRequestId[request.Id]
            }).ToList(),
            LeaveBalance = new DashboardLeaveBalanceViewModel
            {
                Year = year,
                EntitlementDays = annualEntitlement,
                UsedDays = usedVacationDays,
                RemainingDays = remainingVacationDays,
                UsedPercentage = usedPercentage
            },
            TotalWorkedHours = domainEmployee.CalculateTotalWorkedHours(),
            TotalOvertimeHours = domainEmployee.CalculateTotalOvertimeHours(),
            ClockInStartedAt = activeShift?.StartedAtUtc.LocalDateTime,
            ClockInStartedAtUnixMilliseconds = activeShift?.StartedAtUtc.ToUnixTimeMilliseconds()
        };
    }

    public async Task<HomeViewModel?> GetManagerHomeAsync(
        int departmentId,
        CancellationToken cancellationToken = default)
    {
        var department = await context.Departments
            .AsNoTracking()
            .Where(item => item.Id == departmentId)
            .Select(item => new { item.Id, item.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (department is null)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        var absenceHorizon = today.AddDays(14);

        var pendingRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
                request.Status == LeaveStatus.Pending)
            .OrderBy(request => request.StartDate)
            .ThenBy(request => request.Employee.LastName)
            .ThenBy(request => request.Employee.FirstName)
            .Select(request => new
            {
                request.Id,
                request.EmployeeId,
                request.Employee.FirstName,
                request.Employee.LastName,
                request.Employee.TotalVacationDays,
                DepartmentName = request.Employee.Department.Name,
                LeaveTypeName = request.LeaveType.Name,
                request.StartDate,
                request.EndDate,
                request.WorkingDaysCount,
                request.Status,
                HasDepartmentOverlap = context.LeaveRequests.Any(otherRequest =>
                    otherRequest.Id != request.Id &&
                    otherRequest.Employee.DepartmentId == departmentId &&
                    (otherRequest.Status == LeaveStatus.Pending ||
                     otherRequest.Status == LeaveStatus.Approved) &&
                    request.StartDate <= otherRequest.EndDate &&
                    request.EndDate >= otherRequest.StartDate)
            })
            .ToListAsync(cancellationToken);
        var pendingEmployeeIds = pendingRows
            .Select(request => request.EmployeeId)
            .Distinct()
            .ToArray();
        var yearStart = new DateOnly(today.Year, 1, 1);
        var yearEnd = today.Year == 9999
            ? DateOnly.MaxValue
            : new DateOnly(today.Year, 12, 31);
        var vacationHistory = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                pendingEmployeeIds.Contains(request.EmployeeId) &&
                request.Status == LeaveStatus.Approved &&
                request.LeaveType.DeductsFromVacation &&
                request.StartDate <= yearEnd &&
                request.EndDate >= yearStart)
            .Select(request => new
            {
                request.EmployeeId,
                request.StartDate,
                request.EndDate
            })
            .ToListAsync(cancellationToken);
        var employeeEntitlements = pendingRows
            .GroupBy(request => request.EmployeeId)
            .ToDictionary(group => group.Key, group => group.First().TotalVacationDays);
        var employeeBalances = employeeEntitlements.ToDictionary(
            item => item.Key,
            item =>
            {
                var employee = new Employee
                {
                    TotalVacationDays = item.Value,
                    LeaveRequests = vacationHistory
                        .Where(request => request.EmployeeId == item.Key)
                        .Select(request => new LeaveRequest
                        {
                            StartDate = request.StartDate,
                            EndDate = request.EndDate,
                            Status = LeaveStatus.Approved,
                            LeaveType = new LeaveType { DeductsFromVacation = true }
                        })
                        .ToList()
                };
                var entitlement = employee.CalculateAnnualVacationEntitlement(today.Year);
                var used = employee.CalculateUsedVacationDays(today.Year);
                return new DashboardLeaveBalanceViewModel
                {
                    Year = today.Year,
                    EntitlementDays = entitlement,
                    UsedDays = used,
                    RemainingDays = employee.CalculateRemainingVacationDays(today.Year),
                    UsedPercentage = entitlement <= 0
                        ? 0
                        : Math.Clamp((double)used / entitlement * 100, 0, 100)
                };
            });
        var pendingApprovals = pendingRows
            .Select(request => new PendingLeaveApprovalViewModel
            {
                Id = request.Id,
                Employee = new HomeEmployeeViewModel
                {
                    FirstName = request.FirstName,
                    LastName = request.LastName,
                    LeaveBalance = employeeBalances[request.EmployeeId]
                },
                DepartmentName = request.DepartmentName,
                LeaveTypeName = request.LeaveTypeName,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                WorkingDaysCount = request.WorkingDaysCount,
                Status = request.Status,
                HasDepartmentOverlap = request.HasDepartmentOverlap
            })
            .ToList();

        var absences = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
                request.Status == LeaveStatus.Approved &&
                request.EndDate >= today &&
                request.StartDate <= absenceHorizon)
            .OrderBy(request => request.StartDate)
            .ThenBy(request => request.Employee.LastName)
            .ThenBy(request => request.Employee.FirstName)
            .Select(request => new ApprovedAbsenceViewModel
            {
                EmployeeName = request.Employee.FirstName + " " + request.Employee.LastName,
                LeaveTypeName = request.LeaveType.Name,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                WorkingDaysCount = request.WorkingDaysCount,
                Status = request.Status
            })
            .ToListAsync(cancellationToken);

        var monthlyWorkLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.Employee.DepartmentId == departmentId &&
                workLog.Date >= monthStart &&
                workLog.Date < nextMonthStart)
            .ToListAsync(cancellationToken);
        var monthlyHoursByEmployee = monthlyWorkLogs
            .GroupBy(workLog => workLog.EmployeeId)
            .Select(group =>
            {
                var employee = new Employee { WorkLogs = group.ToList() };
                return new
                {
                    EmployeeId = group.Key,
                    RegularHours = employee.CalculateTotalRegularHours(),
                    OvertimeHours = employee.CalculateTotalOvertimeHours()
                };
            })
            .ToList();
        var currentLeaveRequests = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
                (request.Status == LeaveStatus.Pending ||
                 request.Status == LeaveStatus.Approved) &&
                request.StartDate <= today &&
                request.EndDate >= today)
            .Select(request => new
            {
                request.Id,
                HasOverlap = context.LeaveRequests.Any(otherRequest =>
                    otherRequest.Id != request.Id &&
                    otherRequest.Employee.DepartmentId == departmentId &&
                    (otherRequest.Status == LeaveStatus.Pending ||
                     otherRequest.Status == LeaveStatus.Approved) &&
                    otherRequest.StartDate <= today &&
                    otherRequest.EndDate >= today)
            })
            .ToListAsync(cancellationToken);
        var leaveTypeRequests = await context.LeaveTypes
            .AsNoTracking()
            .OrderBy(leaveType => leaveType.Name)
            .Select(leaveType => new
            {
                leaveType.Name,
                RequestCount = leaveType.LeaveRequests.Count(request =>
                    request.Employee.DepartmentId == departmentId)
            })
            .ToListAsync(cancellationToken);
        var employeeCount = await context.Employees
            .AsNoTracking()
            .CountAsync(employee => employee.DepartmentId == departmentId, cancellationToken);
        var departmentOverview = new DepartmentOverviewViewModel
        {
            Name = department.Name,
            EmployeeCount = employeeCount,
            HasCurrentLeaveOverlap = currentLeaveRequests.Any(request => request.HasOverlap),
            MonthlyRegularHours = monthlyHoursByEmployee.Sum(item => item.RegularHours),
            MonthlyOvertimeHours = monthlyHoursByEmployee.Sum(item => item.OvertimeHours)
        };
        var absencesByDepartment = absences.Count == 0
            ? Array.Empty<DepartmentAbsenceGroupViewModel>()
            : new[]
            {
                new DepartmentAbsenceGroupViewModel
                {
                    DepartmentName = department.Name,
                    Absences = absences
                }
            };

        return new HomeViewModel
        {
            PendingLeaveApprovals = pendingApprovals,
            AbsencesByDepartment = absencesByDepartment,
            Departments = [departmentOverview],
            DepartmentChartLabels = [department.Name],
            RegularHoursByDepartment = [departmentOverview.MonthlyRegularHours],
            OvertimeHoursByDepartment = [departmentOverview.MonthlyOvertimeHours],
            LeaveTypeChartLabels = leaveTypeRequests.Select(item => item.Name).ToList(),
            LeaveRequestCountsByType = leaveTypeRequests.Select(item => item.RequestCount).ToList()
        };
    }
}
