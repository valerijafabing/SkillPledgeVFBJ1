using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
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

        var localNow = timeProvider.GetLocalNow();
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var year = today.Year;
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = year == 9999 ? DateOnly.MaxValue : new DateOnly(year, 12, 31);
        var monthStart = new DateOnly(year, today.Month, 1);
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var previousWeekStart = weekStart.AddDays(-7);
        var previousWeekEnd = weekStart.AddDays(-1);
        var workLogPeriodStart = previousWeekStart < yearStart ? previousWeekStart : yearStart;

        var recentWorkLogDates = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog => workLog.EmployeeId == employeeId && workLog.Date <= today)
            .OrderByDescending(workLog => workLog.Date)
            .ThenByDescending(workLog => workLog.StartTime)
            .Take(5)
            .Select(workLog => workLog.Date)
            .ToListAsync(cancellationToken);
        var periodWorkLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.EmployeeId == employeeId &&
                ((workLog.Date >= workLogPeriodStart && workLog.Date <= today) ||
                 recentWorkLogDates.Contains(workLog.Date)))
            .OrderByDescending(workLog => workLog.Date)
            .ThenByDescending(workLog => workLog.StartTime)
            .Select(workLog => new WorkLog
            {
                Id = workLog.Id,
                EmployeeId = workLog.EmployeeId,
                Date = workLog.Date,
                StartTime = workLog.StartTime,
                EndTime = workLog.EndTime,
                BreakDurationMinutes = workLog.BreakDurationMinutes
            })
            .ToListAsync(cancellationToken);
        var yearWorkLogs = periodWorkLogs
            .Where(workLog => workLog.Date >= yearStart && workLog.Date <= today)
            .ToList();
        var recentWorkLogHourBreakdowns = new Employee
        {
            WorkLogs = periodWorkLogs
        }.CalculateWorkLogHourBreakdowns();
        var yearEmployee = new Employee
        {
            TotalVacationDays = employeeData.TotalVacationDays,
            WorkLogs = yearWorkLogs
        };

        var balanceLeaveRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.EmployeeId == employeeId &&
                request.LeaveType.DeductsFromVacation &&
                (request.Status == LeaveStatus.Approved || request.Status == LeaveStatus.Pending) &&
                request.StartDate <= yearEnd &&
                request.EndDate >= yearStart)
            .Select(request => new
            {
                request.StartDate,
                request.EndDate,
                request.Status
            })
            .ToListAsync(cancellationToken);
        yearEmployee.LeaveRequests = balanceLeaveRows
            .Where(request => request.Status == LeaveStatus.Approved)
            .Select(request => new LeaveRequest
            {
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Status = LeaveStatus.Approved,
                LeaveType = new LeaveType { DeductsFromVacation = true }
            })
            .ToList();

        var recentLeaveRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request => request.EmployeeId == employeeId)
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.StartDate)
            .Take(5)
            .Select(request => new
            {
                request.Id,
                LeaveTypeName = request.LeaveType.Name,
                request.StartDate,
                request.EndDate,
                request.WorkingDaysCount,
                request.Status,
                request.RejectionReason,
                request.CreatedAt,
                HasDepartmentOverlap = context.LeaveRequests.Any(otherRequest =>
                    otherRequest.Id != request.Id &&
                    otherRequest.Employee.DepartmentId == employeeData.DepartmentId &&
                    (otherRequest.Status == LeaveStatus.Pending ||
                     otherRequest.Status == LeaveStatus.Approved) &&
                    request.StartDate <= otherRequest.EndDate &&
                    request.EndDate >= otherRequest.StartDate)
            })
            .ToListAsync(cancellationToken);
        var recentLeaveRequests = recentLeaveRows
            .Select(request => CreateLeaveRequestViewModel(
                request.Id,
                request.LeaveTypeName,
                request.StartDate,
                request.EndDate,
                request.WorkingDaysCount,
                request.Status,
                request.RejectionReason,
                request.HasDepartmentOverlap,
                request.CreatedAt,
                today))
            .ToList();

        var upcomingLeaveRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.EmployeeId == employeeId &&
                request.Status == LeaveStatus.Approved &&
                request.EndDate >= today)
            .OrderBy(request => request.StartDate)
            .ThenBy(request => request.Id)
            .Take(5)
            .Select(request => new
            {
                request.Id,
                LeaveTypeName = request.LeaveType.Name,
                request.StartDate,
                request.EndDate,
                request.WorkingDaysCount,
                request.Status,
                request.CreatedAt
            })
            .ToListAsync(cancellationToken);
        var upcomingApprovedLeave = upcomingLeaveRows
            .Select(request => CreateLeaveRequestViewModel(
                request.Id,
                request.LeaveTypeName,
                request.StartDate,
                request.EndDate,
                request.WorkingDaysCount,
                request.Status,
                rejectionReason: null,
                hasDepartmentOverlap: false,
                request.CreatedAt,
                today))
            .ToList();

        var activeShift = await context.ActiveShifts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                shift => shift.EmployeeId == employeeId,
                cancellationToken);

        var annualEntitlement = yearEmployee.CalculateAnnualVacationEntitlement(year);
        var usedVacationDays = yearEmployee.CalculateUsedVacationDays(year);
        var remainingVacationDays = yearEmployee.CalculateRemainingVacationDays(year);
        var usedPercentage = annualEntitlement <= 0
            ? 0
            : Math.Clamp((double)usedVacationDays / annualEntitlement * 100, 0, 100);
        var yearWorkLogViewModels = yearWorkLogs.Select(workLog => CreateWorkLogViewModel(
            workLog,
            recentWorkLogHourBreakdowns[workLog]))
            .ToList();
        var recentWorkLogViewModels = periodWorkLogs
            .OrderByDescending(workLog => workLog.Date)
            .ThenByDescending(workLog => workLog.StartTime)
            .Take(5)
            .Select(workLog => CreateWorkLogViewModel(
                workLog,
                recentWorkLogHourBreakdowns[workLog]))
            .ToList();
        var recentActivity = recentWorkLogViewModels
            .Select(workLog => new DashboardActivityViewModel
            {
                ActivityAt = GetLocalShiftTimestamp(workLog.Date, workLog.EndTime, timeProvider.LocalTimeZone),
                WorkLog = workLog
            })
            .Concat(recentLeaveRequests.Select(request => new DashboardActivityViewModel
            {
                ActivityAt = TimeZoneInfo.ConvertTime(
                    new DateTimeOffset(DateTime.SpecifyKind(request.CreatedAtUtc, DateTimeKind.Utc)),
                    timeProvider.LocalTimeZone),
                LeaveRequest = request
            }))
            .OrderByDescending(activity => activity.ActivityAt)
            .Take(5)
            .ToList();
        var pendingLeaveDays = balanceLeaveRows
            .Where(request => request.Status == LeaveStatus.Pending)
            .Sum(request => LeaveRequest.CalculateWorkingDays(
                request.StartDate < yearStart ? yearStart : request.StartDate,
                request.EndDate > yearEnd ? yearEnd : request.EndDate));
        var weeklyWorkLogs = periodWorkLogs
            .Where(workLog => workLog.Date >= weekStart && workLog.Date <= today)
            .ToList();
        var previousWeekWorkLogs = periodWorkLogs
            .Where(workLog => workLog.Date >= previousWeekStart && workLog.Date <= previousWeekEnd)
            .ToList();
        var previousWeekWorkdays = Enumerable.Range(0, 5)
            .Select(day => previousWeekStart.AddDays(day))
            .ToHashSet();
        var recordedPreviousWeekWorkdays = previousWeekWorkLogs
            .Where(workLog => workLog.Date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday)
            .Select(workLog => workLog.Date)
            .ToHashSet();
        var previousWeekWorkedHours = previousWeekWorkLogs
            .Sum(workLog => workLog.CalculateDurationHours());
        var yearToDateWorkedHours = yearEmployee.CalculateTotalWorkedHours();
        var yearToDateOvertimeHours = yearEmployee.CalculateTotalOvertimeHours(yearStart, today);

        return new DashboardViewModel
        {
            Employee = new DashboardEmployeeViewModel
            {
                EmployeeId = employeeData.Id,
                FirstName = employeeData.FirstName,
                LastName = employeeData.LastName,
                DepartmentName = employeeData.DepartmentName,
                AvatarInitials = EmployeeNameFormatter.GetInitials(
                    employeeData.FirstName,
                    employeeData.LastName)
            },
            CurrentDate = today,
            WorkLogs = yearWorkLogViewModels,
            RecentWorkLogs = recentWorkLogViewModels,
            LeaveRequests = recentLeaveRequests,
            RecentLeaveRequests = recentLeaveRequests,
            UpcomingApprovedLeave = upcomingApprovedLeave,
            RecentActivity = recentActivity,
            LeaveBalance = new DashboardLeaveBalanceViewModel
            {
                Year = year,
                EntitlementDays = annualEntitlement,
                UsedDays = usedVacationDays,
                RemainingDays = remainingVacationDays,
                UsedPercentage = usedPercentage
            },
            TotalWorkedHours = yearToDateWorkedHours,
            TotalOvertimeHours = yearToDateOvertimeHours,
            WeeklyWorkedHours = weeklyWorkLogs
                .Sum(workLog => workLog.CalculateDurationHours()),
            PreviousWeekWorkedHours = previousWeekWorkedHours,
            WeeklyHoursDifference = weeklyWorkLogs.Sum(workLog => workLog.CalculateDurationHours()) -
                                    previousWeekWorkedHours,
            HasPreviousWeekComparison = previousWeekWorkdays.All(recordedPreviousWeekWorkdays.Contains),
            MonthlyWorkedHours = yearWorkLogs
                .Where(workLog => workLog.Date >= monthStart && workLog.Date <= today)
                .Sum(workLog => workLog.CalculateDurationHours()),
            MonthlyWorkdaysCount = yearWorkLogs
                .Where(workLog => workLog.Date >= monthStart && workLog.Date <= today)
                .Select(workLog => workLog.Date)
                .Distinct()
                .Count(),
            YearToDateWorkedHours = yearToDateWorkedHours,
            YearToDateOvertimeHours = yearToDateOvertimeHours,
            YearToDateWorkLogCount = yearWorkLogs.Count,
            PendingLeaveDays = pendingLeaveDays,
            Greeting = GetGreeting(localNow.Hour),
            ShiftClock = CreateShiftClockViewModel(activeShift)
        };
    }

    public async Task<YourYearViewModel?> GetEmployeeYearSummaryAsync(
        int employeeId,
        int year,
        CancellationToken cancellationToken = default)
    {
        if (year is < 1 or > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        var employee = await context.Employees
            .AsNoTracking()
            .Where(item => item.Id == employeeId)
            .Select(item => new { item.Id, item.TotalVacationDays })
            .SingleOrDefaultAsync(cancellationToken);
        if (employee is null)
        {
            return null;
        }

        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = new DateOnly(year, 12, 31);
        var workLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.EmployeeId == employeeId &&
                workLog.Date >= yearStart &&
                workLog.Date <= yearEnd)
            .OrderBy(workLog => workLog.Date)
            .ThenBy(workLog => workLog.StartTime)
            .Select(workLog => new WorkLog
            {
                Id = workLog.Id,
                EmployeeId = workLog.EmployeeId,
                Date = workLog.Date,
                StartTime = workLog.StartTime,
                EndTime = workLog.EndTime,
                BreakDurationMinutes = workLog.BreakDurationMinutes
            })
            .ToListAsync(cancellationToken);
        var approvedLeaveRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.EmployeeId == employeeId &&
                request.Status == LeaveStatus.Approved &&
                request.StartDate <= yearEnd &&
                request.EndDate >= yearStart)
            .Select(request => new
            {
                request.StartDate,
                request.EndDate,
                request.LeaveType.DeductsFromVacation
            })
            .ToListAsync(cancellationToken);

        var annualLeaveEmployee = new Employee
        {
            TotalVacationDays = employee.TotalVacationDays,
            WorkLogs = workLogs,
            LeaveRequests = approvedLeaveRows
                .Where(request => request.DeductsFromVacation)
                .Select(request => new LeaveRequest
                {
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    Status = LeaveStatus.Approved,
                    LeaveType = new LeaveType { DeductsFromVacation = true }
                })
                .ToList()
        };
        var totalHours = workLogs.Sum(workLog => workLog.CalculateDurationHours());
        var recordedWorkdays = workLogs
            .Select(workLog => workLog.Date)
            .Distinct()
            .Count();
        var currentYear = timeProvider.GetLocalNow().Year;

        return new YourYearViewModel
        {
            Year = year,
            CurrentYear = currentYear,
            AvailableYears = Enumerable
                .Range(Math.Max(1, currentYear - 9), Math.Min(10, currentYear))
                .Reverse()
                .ToList(),
            TotalWorkingHours = totalHours,
            OvertimeHours = annualLeaveEmployee.CalculateTotalOvertimeHours(yearStart, yearEnd),
            AnnualLeaveDaysUsed = annualLeaveEmployee.CalculateUsedVacationDays(year),
            WorkLogCount = workLogs.Count,
            ApprovedLeaveRequestCount = approvedLeaveRows.Count,
            AverageHoursPerRecordedWorkday = recordedWorkdays == 0 ? 0 : totalHours / recordedWorkdays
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
            .Select(employee => new
            {
                employee.UserId,
                employee.FirstName,
                employee.LastName
            })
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
        var activeShift = await context.ActiveShifts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                shift => shift.EmployeeId == managerEmployeeId,
                cancellationToken);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var trendStart = monthStart.AddMonths(-5);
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
                request.Employee.UserId != managerFirstName.UserId &&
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
                    AvatarInitials = EmployeeNameFormatter.GetInitials(
                        request.FirstName,
                        request.LastName),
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
                DepartmentName = department.Name,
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
                workLog.Date >= trendStart &&
                workLog.Date <= today)
            .ToListAsync(cancellationToken);
        var currentMonthWorkLogs = monthlyWorkLogs
            .Where(workLog => workLog.Date >= monthStart)
            .ToList();
        var monthlyHoursByEmployee = currentMonthWorkLogs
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

        var overtimeByMonth = monthlyWorkLogs
            .GroupBy(workLog => new { workLog.Date.Year, workLog.Date.Month })
            .OrderBy(group => group.Key.Year)
            .ThenBy(group => group.Key.Month)
            .Select(group => new
            {
                Date = new DateOnly(group.Key.Year, group.Key.Month, 1),
                OvertimeHours = group
                    .GroupBy(workLog => workLog.EmployeeId)
                    .Sum(employeeLogs => new Employee
                    {
                        WorkLogs = employeeLogs.ToList()
                    }.CalculateTotalOvertimeHours())
            })
            .ToList();
        var hasMonthlyOvertimeTrend = overtimeByMonth.Count >= 3;

        var recentLeaveCreatedRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
                request.CreatedAt <= localNow.UtcDateTime)
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(8)
            .Select(request => new
            {
                EmployeeName = request.Employee.FirstName + " " + request.Employee.LastName,
                LeaveTypeName = request.LeaveType.Name,
                request.StartDate,
                request.EndDate,
                request.CreatedAt
            })
            .ToListAsync(cancellationToken);
        var recentLeaveReviewedRows = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
                request.ReviewedAt.HasValue &&
                (request.Status == LeaveStatus.Approved ||
                 request.Status == LeaveStatus.Rejected) &&
                request.ReviewedAt <= localNow.UtcDateTime)
            .OrderByDescending(request => request.ReviewedAt)
            .ThenByDescending(request => request.Id)
            .Take(8)
            .Select(request => new
            {
                EmployeeName = request.Employee.FirstName + " " + request.Employee.LastName,
                LeaveTypeName = request.LeaveType.Name,
                request.StartDate,
                request.EndDate,
                request.Status,
                ReviewedAt = request.ReviewedAt!.Value
            })
            .ToListAsync(cancellationToken);
        var recentWorkLogRows = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.Employee.DepartmentId == departmentId &&
                workLog.CreatedAt <= localNow.UtcDateTime)
            .OrderByDescending(workLog => workLog.CreatedAt)
            .ThenByDescending(workLog => workLog.Id)
            .Take(8)
            .Select(workLog => new
            {
                EmployeeName = workLog.Employee.FirstName + " " + workLog.Employee.LastName,
                workLog.Date,
                workLog.StartTime,
                workLog.EndTime,
                workLog.BreakDurationMinutes,
                workLog.CreatedAt
            })
            .ToListAsync(cancellationToken);
        var recentActivity = recentLeaveCreatedRows
            .Select(request => new ManagerRecentActivityViewModel
            {
                Title = "Leave request submitted",
                EmployeeName = request.EmployeeName,
                Detail = $"{request.LeaveTypeName} · {request.StartDate:MMM d}–{request.EndDate:MMM d, yyyy}",
                ActivityAt = GetLocalTimestamp(request.CreatedAt, timeProvider.LocalTimeZone)
            })
            .Concat(recentLeaveReviewedRows.Select(request =>
                new ManagerRecentActivityViewModel
                {
                    Title = request.Status == LeaveStatus.Approved
                        ? "Leave request approved"
                        : "Leave request rejected",
                    EmployeeName = request.EmployeeName,
                    Detail = $"{request.LeaveTypeName} · {request.StartDate:MMM d}–{request.EndDate:MMM d, yyyy}",
                    ActivityAt = GetLocalTimestamp(request.ReviewedAt, timeProvider.LocalTimeZone)
                }))
            .Concat(recentWorkLogRows.Select(workLog =>
            {
                var domainWorkLog = new WorkLog
                {
                    Date = workLog.Date,
                    StartTime = workLog.StartTime,
                    EndTime = workLog.EndTime,
                    BreakDurationMinutes = workLog.BreakDurationMinutes
                };
                return new ManagerRecentActivityViewModel
                {
                    Title = "Work hours recorded",
                    EmployeeName = workLog.EmployeeName,
                    Detail = $"{workLog.Date:MMM d} · {domainWorkLog.CalculateDurationHours():0.##} hours",
                    ActivityAt = GetLocalTimestamp(workLog.CreatedAt, timeProvider.LocalTimeZone)
                };
            }))
            .OrderByDescending(activity => activity.ActivityAt)
            .Take(8)
            .ToList();

        var monthlyRegularHours = departmentEmployees.Sum(employee => employee.MonthlyRegularHours);
        var monthlyOvertimeHours = departmentEmployees.Sum(employee => employee.MonthlyOvertimeHours);
        var employeeCount = employees.Count;
        var employeesOnLeaveCount = employeesOnLeave.Count;

        return new ManagerDashboardViewModel
        {
            Greeting = GetGreeting(localNow.Hour),
            ManagerFirstName = managerFirstName.FirstName,
            ManagerAvatarInitials = EmployeeNameFormatter.GetInitials(
                managerFirstName.FirstName,
                managerFirstName.LastName),
            ShiftClock = CreateShiftClockViewModel(activeShift),
            DepartmentName = department.Name,
            CurrentDate = today,
            EmployeeCount = employeeCount,
            PendingLeaveCount = pendingApprovals.Count,
            EmployeesOnLeaveCount = employeesOnLeaveCount,
            AvailableTodayCount = Math.Max(0, employeeCount - employeesOnLeaveCount),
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
            LeaveRequestCountsByType = leaveTypeRequests.Select(item => item.RequestCount).ToList(),
            HasMonthlyOvertimeTrend = hasMonthlyOvertimeTrend,
            MonthlyOvertimeTrendLabels = hasMonthlyOvertimeTrend
                ? overtimeByMonth
                    .Select(item => item.Date.ToString(
                        "MMM yy",
                        System.Globalization.CultureInfo.InvariantCulture))
                    .ToList()
                : [],
            MonthlyOvertimeTrendHours = hasMonthlyOvertimeTrend
                ? overtimeByMonth.Select(item => item.OvertimeHours).ToList()
                : [],
            RecentActivity = recentActivity
        };
    }

    private static DashboardWorkLogViewModel CreateWorkLogViewModel(
        WorkLog workLog,
        WorkLogHourBreakdown breakdown) =>
        new()
        {
            Id = workLog.Id,
            Date = workLog.Date,
            StartTime = workLog.StartTime,
            EndTime = workLog.EndTime,
            BreakDurationMinutes = workLog.BreakDurationMinutes,
            DurationHours = workLog.CalculateDurationHours(),
            RegularHours = breakdown.RegularHours,
            OvertimeHours = breakdown.OvertimeHours
        };

    private static DashboardLeaveRequestViewModel CreateLeaveRequestViewModel(
        int id,
        string leaveTypeName,
        DateOnly startDate,
        DateOnly endDate,
        int workingDaysCount,
        LeaveStatus status,
        string? rejectionReason,
        bool hasDepartmentOverlap,
        DateTime createdAtUtc,
        DateOnly today) =>
        new()
        {
            Id = id,
            LeaveTypeName = leaveTypeName,
            StartDate = startDate,
            EndDate = endDate,
            WorkingDaysCount = workingDaysCount,
            Status = status,
            RejectionReason = rejectionReason,
            HasDepartmentOverlap = hasDepartmentOverlap,
            CreatedAtUtc = createdAtUtc,
            DaysUntilStart = Math.Max(0, startDate.DayNumber - today.DayNumber),
            IsCurrentlyActive = startDate <= today && endDate >= today
        };

    private static DateTimeOffset GetLocalShiftTimestamp(
        DateOnly date,
        TimeOnly time,
        TimeZoneInfo localTimeZone)
    {
        var localDateTime = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(localDateTime, localTimeZone.GetUtcOffset(localDateTime));
    }

    private ShiftClockViewModel CreateShiftClockViewModel(ActiveShift? activeShift)
    {
        if (activeShift is null)
        {
            return new ShiftClockViewModel();
        }

        var startedAtLocal = TimeZoneInfo.ConvertTime(
            activeShift.StartedAtUtc,
            timeProvider.LocalTimeZone);
        return new ShiftClockViewModel
        {
            StartedAtLocal = startedAtLocal.DateTime,
            StartedAtUnixMilliseconds = activeShift.StartedAtUtc.ToUnixTimeMilliseconds()
        };
    }

    private static DateTimeOffset GetLocalTimestamp(
        DateTime utcTimestamp,
        TimeZoneInfo localTimeZone)
    {
        var timestamp = new DateTimeOffset(
            DateTime.SpecifyKind(utcTimestamp, DateTimeKind.Utc));
        return TimeZoneInfo.ConvertTime(timestamp, localTimeZone);
    }

    private static string GetGreeting(int hour) =>
        hour < 12 ? "Good morning" :
        hour < 18 ? "Good afternoon" : "Good evening";
}
