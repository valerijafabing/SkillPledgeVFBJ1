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
                employee.Id,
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
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.StartDate)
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
        var localNow = timeProvider.GetLocalNow();
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var year = today.Year;
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = year == 9999 ? DateOnly.MaxValue : new DateOnly(year, 12, 31);
        var monthStart = new DateOnly(year, today.Month, 1);
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var annualEntitlement = domainEmployee.CalculateAnnualVacationEntitlement(year);
        var usedVacationDays = domainEmployee.CalculateUsedVacationDays(year);
        var remainingVacationDays = domainEmployee.CalculateRemainingVacationDays(year);
        var usedPercentage = annualEntitlement <= 0
            ? 0
            : Math.Clamp((double)usedVacationDays / annualEntitlement * 100, 0, 100);
        var workLogViewModels = workLogs.Select(workLog => new DashboardWorkLogViewModel
        {
            Id = workLog.Id,
            Date = workLog.Date,
            StartTime = workLog.StartTime,
            EndTime = workLog.EndTime,
            BreakDurationMinutes = workLog.BreakDurationMinutes,
            DurationHours = workLog.CalculateDurationHours(),
            RegularHours = hourBreakdowns[workLog].RegularHours,
            OvertimeHours = hourBreakdowns[workLog].OvertimeHours
        }).ToList();
        var leaveRequestViewModels = leaveRequests.Select(request => new DashboardLeaveRequestViewModel
        {
            Id = request.Id,
            LeaveTypeName = request.LeaveType.Name,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            WorkingDaysCount = request.WorkingDaysCount,
            Status = request.Status,
            RejectionReason = request.RejectionReason,
            HasDepartmentOverlap = overlapByRequestId[request.Id]
        }).ToList();
        var pendingLeaveDays = leaveRequests
            .Where(request =>
                request.Status == LeaveStatus.Pending &&
                request.LeaveType.DeductsFromVacation &&
                request.StartDate <= yearEnd &&
                request.EndDate >= yearStart)
            .Sum(request => LeaveRequest.CalculateWorkingDays(
                request.StartDate < yearStart ? yearStart : request.StartDate,
                request.EndDate > yearEnd ? yearEnd : request.EndDate));
        var upcomingApprovedLeave = leaveRequestViewModels
            .Where(request =>
                request.Status == LeaveStatus.Approved &&
                request.EndDate >= today)
            .OrderBy(request => request.StartDate)
            .ToList();

        return new DashboardViewModel
        {
            Employee = new DashboardEmployeeViewModel
            {
                EmployeeId = employeeData.Id,
                FirstName = employeeData.FirstName,
                LastName = employeeData.LastName,
                DepartmentName = employeeData.DepartmentName
            },
            WorkLogs = workLogViewModels,
            RecentWorkLogs = workLogViewModels.Take(5).ToList(),
            LeaveRequests = leaveRequestViewModels,
            RecentLeaveRequests = leaveRequestViewModels.Take(5).ToList(),
            UpcomingApprovedLeave = upcomingApprovedLeave,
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
            WeeklyWorkedHours = workLogs
                .Where(workLog => workLog.Date >= weekStart && workLog.Date <= today)
                .Sum(workLog => workLog.CalculateDurationHours()),
            MonthlyWorkedHours = workLogs
                .Where(workLog => workLog.Date >= monthStart && workLog.Date <= today)
                .Sum(workLog => workLog.CalculateDurationHours()),
            YearToDateOvertimeHours = domainEmployee.CalculateTotalOvertimeHours(yearStart, today),
            PendingLeaveDays = pendingLeaveDays,
            Greeting = GetGreeting(localNow.Hour),
            ClockInStartedAt = activeShift?.StartedAtUtc.LocalDateTime,
            ClockInStartedAtUnixMilliseconds = activeShift?.StartedAtUtc.ToUnixTimeMilliseconds()
        };
    }

    public async Task<ManagerDashboardViewModel?> GetManagerHomeAsync(
        int managerEmployeeId,
        int departmentId,
        CancellationToken cancellationToken = default)
    {
        var managerFirstName = await context.Employees
            .AsNoTracking()
            .Where(employee =>
                employee.Id == managerEmployeeId &&
                employee.DepartmentId == departmentId)
            .Select(employee => employee.FirstName)
            .SingleOrDefaultAsync(cancellationToken);
        if (managerFirstName is null)
        {
            return null;
        }

        var department = await context.Departments
            .AsNoTracking()
            .Where(item => item.Id == departmentId)
            .Select(item => new { item.Id, item.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (department is null)
        {
            return null;
        }

        var localNow = timeProvider.GetLocalNow();
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var yearStart = new DateOnly(today.Year, 1, 1);
        var yearEnd = today.Year == 9999
            ? DateOnly.MaxValue
            : new DateOnly(today.Year, 12, 31);
        var absenceHorizon = today.AddDays(14);

        var employees = await context.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == departmentId)
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .Select(employee => new
            {
                employee.Id,
                employee.FirstName,
                employee.LastName,
                employee.TotalVacationDays
            })
            .ToListAsync(cancellationToken);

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

        var vacationHistory = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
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
        var employeeBalances = employees.ToDictionary(
            employee => employee.Id,
            employee =>
            {
                var domainEmployee = new Employee
                {
                    TotalVacationDays = employee.TotalVacationDays,
                    LeaveRequests = vacationHistory
                        .Where(request => request.EmployeeId == employee.Id)
                        .Select(request => new LeaveRequest
                        {
                            StartDate = request.StartDate,
                            EndDate = request.EndDate,
                            Status = LeaveStatus.Approved,
                            LeaveType = new LeaveType { DeductsFromVacation = true }
                        })
                        .ToList()
                };
                var entitlement = domainEmployee.CalculateAnnualVacationEntitlement(today.Year);
                var used = domainEmployee.CalculateUsedVacationDays(today.Year);
                return new DashboardLeaveBalanceViewModel
                {
                    Year = today.Year,
                    EntitlementDays = entitlement,
                    UsedDays = used,
                    RemainingDays = domainEmployee.CalculateRemainingVacationDays(today.Year),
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
                EmployeeId = request.EmployeeId,
                EmployeeName = request.Employee.FirstName + " " + request.Employee.LastName,
                LeaveTypeName = request.LeaveType.Name,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                WorkingDaysCount = request.WorkingDaysCount,
                Status = request.Status
            })
            .ToListAsync(cancellationToken);
        var employeesOnLeave = absences
            .Where(absence => absence.StartDate <= today && absence.EndDate >= today)
            .Select(absence => absence.EmployeeId)
            .Distinct()
            .ToHashSet();
        var upcomingAbsenceCount = absences
            .Where(absence => absence.StartDate > today)
            .Select(absence => absence.EmployeeId)
            .Distinct()
            .Count();

        var monthlyWorkLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.Employee.DepartmentId == departmentId &&
                workLog.Date >= monthStart &&
                workLog.Date <= today)
            .ToListAsync(cancellationToken);
        var monthlyHoursByEmployee = monthlyWorkLogs
            .GroupBy(workLog => workLog.EmployeeId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var domainEmployee = new Employee { WorkLogs = group.ToList() };
                    return new
                    {
                        RegularHours = domainEmployee.CalculateTotalRegularHours(),
                        OvertimeHours = domainEmployee.CalculateTotalOvertimeHours()
                    };
                });
        var departmentEmployees = employees
            .Select(employee =>
            {
                var monthlyHours = monthlyHoursByEmployee.GetValueOrDefault(employee.Id);
                return new DepartmentEmployeeSummaryViewModel
                {
                    Id = employee.Id,
                    FirstName = employee.FirstName,
                    LastName = employee.LastName,
                    IsOnLeaveToday = employeesOnLeave.Contains(employee.Id),
                    LeaveBalance = employeeBalances[employee.Id],
                    MonthlyRegularHours = monthlyHours?.RegularHours ?? 0,
                    MonthlyOvertimeHours = monthlyHours?.OvertimeHours ?? 0
                };
            })
            .ToList();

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

        var monthlyRegularHours = departmentEmployees.Sum(employee => employee.MonthlyRegularHours);
        var monthlyOvertimeHours = departmentEmployees.Sum(employee => employee.MonthlyOvertimeHours);
        var employeeCount = employees.Count;
        var employeesOnLeaveCount = employeesOnLeave.Count;

        return new ManagerDashboardViewModel
        {
            Greeting = GetGreeting(localNow.Hour),
            ManagerFirstName = managerFirstName,
            DepartmentName = department.Name,
            EmployeeCount = employeeCount,
            PendingLeaveCount = pendingApprovals.Count,
            EmployeesOnLeaveCount = employeesOnLeaveCount,
            UpcomingAbsenceCount = upcomingAbsenceCount,
            MonthlyRegularHours = monthlyRegularHours,
            MonthlyOvertimeHours = monthlyOvertimeHours,
            Employees = departmentEmployees,
            PendingLeaveApprovals = pendingApprovals,
            UpcomingAbsences = absences,
            DepartmentChartLabels = [department.Name],
            RegularHoursByDepartment = [monthlyRegularHours],
            OvertimeHoursByDepartment = [monthlyOvertimeHours],
            EmployeeCountsByDepartment = [employeeCount],
            EmployeesOnLeaveByDepartment = [employeesOnLeaveCount],
            LeaveTypeChartLabels = leaveTypeRequests.Select(item => item.Name).ToList(),
            LeaveRequestCountsByType = leaveTypeRequests.Select(item => item.RequestCount).ToList()
        };
    }

    private static string GetGreeting(int hour) =>
        hour < 12 ? "Good morning" :
        hour < 18 ? "Good afternoon" : "Good evening";
}
