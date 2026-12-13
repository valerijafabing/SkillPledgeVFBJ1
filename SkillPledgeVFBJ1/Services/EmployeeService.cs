using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;

namespace SkillPledgeVFBJ1.Services;

public sealed class EmployeeService(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    RoleManager<IdentityRole> roleManager,
    TimeProvider timeProvider) : IEmployeeService
{
    private const int PageSize = 12;

    public async Task<EmployeeDirectoryViewModel> GetDirectoryAsync(
        int departmentId,
        string? search,
        string? sort,
        int page,
        CancellationToken cancellationToken = default)
    {
        var selectedSort = sort?.ToLowerInvariant() switch
        {
            "vacation" => "vacation",
            "overtime" => "overtime",
            _ => "name"
        };
        var searchTerm = search?.Trim();
        var query = context.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == departmentId);
        if (!string.IsNullOrEmpty(searchTerm))
        {
            query = query.Where(employee =>
                employee.FirstName.Contains(searchTerm) ||
                employee.LastName.Contains(searchTerm) ||
                employee.OIB.Contains(searchTerm));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var pageCount = (int)Math.Ceiling(totalCount / (double)PageSize);
        var selectedPage = pageCount == 0 ? 1 : Math.Clamp(page, 1, pageCount);
        IQueryable<Employee> employeeQuery = query
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName);
        if (selectedSort == "name")
        {
            employeeQuery = employeeQuery
                .Skip((selectedPage - 1) * PageSize)
                .Take(PageSize);
        }

        var employees = await employeeQuery
            .Select(employee => new EmployeeRow
            {
                Id = employee.Id,
                UserId = employee.UserId,
                FirstName = employee.FirstName,
                LastName = employee.LastName,
                TeamSize = employee.TeamSize,
                TotalVacationDays = employee.TotalVacationDays,
                DepartmentName = employee.Department.Name
            })
            .ToListAsync(cancellationToken);
        var employeeIds = employees.Select(employee => employee.Id).ToArray();
        var today = timeProvider.GetLocalNow();
        var year = today.Year;
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = year == 9999 ? DateOnly.MaxValue : new DateOnly(year, 12, 31);
        var monthStart = new DateOnly(year, today.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        var dailyHours = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog => employeeIds.Contains(workLog.EmployeeId))
            .GroupBy(workLog => new { workLog.EmployeeId, workLog.Date })
            .Select(day => new
            {
                day.Key.EmployeeId,
                day.Key.Date,
                NetHours = day.Sum(workLog =>
                    (workLog.EndTime.Hour * 60 +
                     workLog.EndTime.Minute -
                     workLog.StartTime.Hour * 60 -
                     workLog.StartTime.Minute -
                     workLog.BreakDurationMinutes) / 60.0)
            })
            .ToListAsync(cancellationToken);
        var vacationHistory = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                employeeIds.Contains(request.EmployeeId) &&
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
        var managerUserIds = (await userManager.GetUsersInRoleAsync("Manager"))
            .Select(user => user.Id)
            .ToHashSet(StringComparer.Ordinal);

        var cards = employees.Select(employee =>
        {
            var leaveRequests = vacationHistory
                .Where(request => request.EmployeeId == employee.Id)
                .Select(request => new LeaveRequest
                {
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    Status = LeaveStatus.Approved,
                    LeaveType = new LeaveType { DeductsFromVacation = true }
                })
                .ToList();
            var domainEmployee = new Employee
            {
                TotalVacationDays = employee.TotalVacationDays,
                LeaveRequests = leaveRequests
            };
            var entitlement = domainEmployee.CalculateAnnualVacationEntitlement(year);
            var usedDays = domainEmployee.CalculateUsedVacationDays(year);
            var remainingDays = domainEmployee.CalculateRemainingVacationDays(year);
            var employeeDays = dailyHours.Where(item => item.EmployeeId == employee.Id).ToList();
            var monthlyOvertime = employeeDays
                .Where(item => item.Date >= monthStart && item.Date < nextMonthStart)
                .Sum(item => Math.Max(0, item.NetHours - WorkPulseRules.StandardDailyHours));
            var totalWorkedHours = employeeDays.Sum(item => item.NetHours);
            var totalOvertimeHours = employeeDays
                .Sum(item => Math.Max(0, item.NetHours - WorkPulseRules.StandardDailyHours));
            var isManager = managerUserIds.Contains(employee.UserId);
            return new EmployeeCardViewModel
            {
                Id = employee.Id,
                FirstName = employee.FirstName,
                LastName = employee.LastName,
                DepartmentName = employee.DepartmentName,
                IsManager = isManager,
                TeamSize = employee.TeamSize,
                EntitlementDays = entitlement,
                UsedVacationDays = usedDays,
                RemainingVacationDays = remainingDays,
                VacationUsedPercentage = entitlement <= 0
                    ? 0
                    : Math.Clamp((double)usedDays / entitlement * 100, 0, 100),
                TotalWorkedHours = totalWorkedHours,
                TotalOvertimeHours = totalOvertimeHours,
                MonthlyOvertimeHours = monthlyOvertime,
                MonthlyBonus = isManager ? 0 : monthlyOvertime * 8.50,
                ManagerAllowance = isManager ? 150 + 15 * employee.TeamSize : 0
            };
        });

        var orderedCards = selectedSort switch
        {
            "vacation" => cards
                .OrderBy(card => card.RemainingVacationDays)
                .ThenBy(card => card.LastName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(card => card.FirstName, StringComparer.OrdinalIgnoreCase),
            "overtime" => cards
                .OrderByDescending(card => card.TotalOvertimeHours)
                .ThenBy(card => card.LastName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(card => card.FirstName, StringComparer.OrdinalIgnoreCase),
            _ => cards
                .OrderBy(card => card.LastName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(card => card.FirstName, StringComparer.OrdinalIgnoreCase)
        };
        var materializedCards = selectedSort == "name"
            ? orderedCards.ToList()
            : orderedCards
                .Skip((selectedPage - 1) * PageSize)
                .Take(PageSize)
                .ToList();
        var departmentName = employees.FirstOrDefault()?.DepartmentName ?? string.Empty;

        return new EmployeeDirectoryViewModel
        {
            Items = materializedCards,
            Page = selectedPage,
            PageCount = pageCount,
            TotalCount = totalCount,
            Search = searchTerm ?? string.Empty,
            DepartmentId = departmentId,
            DepartmentName = departmentName,
            Sort = selectedSort
        };
    }

    public async Task<EmployeeProvisioningResult> ProvisionAsync(
        CreateEmployeeViewModel model,
        int departmentId,
        CancellationToken cancellationToken = default)
    {
        var email = model.Email.Trim();
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return new EmployeeProvisioningResult(
                EmployeeProvisioningStatus.EmailAlreadyExists);
        }

        if (await context.Employees.AnyAsync(
                employee => employee.OIB == model.OIB,
                cancellationToken))
        {
            return new EmployeeProvisioningResult(
                EmployeeProvisioningStatus.OibAlreadyExists);
        }

        if (!await roleManager.RoleExistsAsync("Employee"))
        {
            var createRoleResult = await roleManager.CreateAsync(new IdentityRole("Employee"));
            if (!createRoleResult.Succeeded)
            {
                return IdentityFailure(createRoleResult);
            }
        }

        var user = new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = false
        };
        var createUserResult = await userManager.CreateAsync(user);
        if (!createUserResult.Succeeded)
        {
            return IdentityFailure(createUserResult);
        }

        var addRoleResult = await userManager.AddToRoleAsync(user, "Employee");
        if (!addRoleResult.Succeeded)
        {
            return IdentityFailure(addRoleResult);
        }

        context.Employees.Add(new Employee
        {
            UserId = user.Id,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            OIB = model.OIB,
            DepartmentId = departmentId,
            TotalVacationDays = model.TotalVacationDays
        });
        await context.SaveChangesAsync(cancellationToken);

        var confirmationToken = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var setupUrl =
            $"/Identity/Account/SetPassword?email={Uri.EscapeDataString(email)}&code={Uri.EscapeDataString(confirmationToken)}";
        await transaction.CommitAsync(cancellationToken);

        return new EmployeeProvisioningResult(
            EmployeeProvisioningStatus.Succeeded,
            new EmployeeProvisionedViewModel
            {
                Email = email,
                SetupUrl = setupUrl
            });
    }

    private static EmployeeProvisioningResult IdentityFailure(IdentityResult result) =>
        new(
            EmployeeProvisioningStatus.IdentityOperationFailed,
            Errors: result.Errors.Select(error => error.Description).ToArray());

    private sealed class EmployeeRow
    {
        public int Id { get; init; }

        public string UserId { get; init; } = string.Empty;

        public string FirstName { get; init; } = string.Empty;

        public string LastName { get; init; } = string.Empty;

        public int TeamSize { get; init; }

        public int TotalVacationDays { get; init; }

        public string DepartmentName { get; init; } = string.Empty;
    }
}
