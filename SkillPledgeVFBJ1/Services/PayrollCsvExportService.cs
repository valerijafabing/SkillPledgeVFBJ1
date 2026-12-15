using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Services;

public sealed class PayrollCsvExportService(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    TimeProvider timeProvider) : IPayrollCsvExportService
{
    public async Task<PayrollCsvExport> CreateDepartmentExportAsync(
        int departmentId,
        CancellationToken cancellationToken = default)
    {
        var reportDate = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var monthStart = new DateOnly(reportDate.Year, reportDate.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        var yearStart = new DateOnly(reportDate.Year, 1, 1);
        var yearEnd = new DateOnly(reportDate.Year, 12, 31);

        var employees = await context.Employees
            .AsNoTracking()
            .Where(employee => employee.DepartmentId == departmentId)
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .Select(employee => new PayrollEmployeeRow(
                employee.Id,
                employee.UserId,
                employee.OIB,
                employee.FirstName,
                employee.LastName,
                employee.Department.Name,
                employee.TotalVacationDays))
            .ToListAsync(cancellationToken);

        var workLogs = await context.WorkLogs
            .AsNoTracking()
            .Where(workLog =>
                workLog.Employee.DepartmentId == departmentId &&
                workLog.Date >= monthStart &&
                workLog.Date < nextMonthStart)
            .Select(workLog => new PayrollWorkLogRow(
                workLog.EmployeeId,
                workLog.Date,
                workLog.StartTime,
                workLog.EndTime,
                workLog.BreakDurationMinutes))
            .ToListAsync(cancellationToken);
        var leaveRequests = await context.LeaveRequests
            .AsNoTracking()
            .Where(request =>
                request.Employee.DepartmentId == departmentId &&
                request.Status == LeaveStatus.Approved &&
                request.LeaveType.DeductsFromVacation &&
                request.StartDate <= yearEnd &&
                request.EndDate >= yearStart)
            .Select(request => new PayrollLeaveRow(
                request.EmployeeId,
                request.StartDate,
                request.EndDate))
            .ToListAsync(cancellationToken);
        var workLogsByEmployee = workLogs
            .GroupBy(workLog => workLog.EmployeeId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(workLog => new WorkLog
                {
                    EmployeeId = group.Key,
                    Date = workLog.Date,
                    StartTime = workLog.StartTime,
                    EndTime = workLog.EndTime,
                    BreakDurationMinutes = workLog.BreakDurationMinutes
                }).ToList());
        var leaveRequestsByEmployee = leaveRequests
            .GroupBy(request => request.EmployeeId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(request => new LeaveRequest
                {
                    StartDate = request.StartDate,
                    EndDate = request.EndDate,
                    Status = LeaveStatus.Approved,
                    LeaveType = new LeaveType { DeductsFromVacation = true }
                }).ToList());
        var managerUserIds = (await userManager.GetUsersInRoleAsync("Manager"))
            .Select(user => user.Id)
            .ToHashSet(StringComparer.Ordinal);

        var content = new MemoryStream();
        await using (var writer = new StreamWriter(
            content,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            bufferSize: 1024,
            leaveOpen: true))
        {
            await writer.WriteLineAsync(
                "OIB,FirstName,LastName,Department,Role,TotalWorkedHours,RegularHours,OvertimeHours,TotalVacationDays,RemainingVacationDays");

            foreach (var employeeRow in employees)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var employee = new Employee
                {
                    TotalVacationDays = employeeRow.TotalVacationDays,
                    WorkLogs = workLogsByEmployee.GetValueOrDefault(employeeRow.Id) ?? [],
                    LeaveRequests = leaveRequestsByEmployee.GetValueOrDefault(employeeRow.Id) ?? []
                };
                var totalWorkedHours = employee.CalculateTotalWorkedHours();
                var overtimeHours = employee.CalculateTotalOvertimeHours(
                    monthStart,
                    nextMonthStart.AddDays(-1));
                var fields = new[]
                {
                    employeeRow.Oib,
                    employeeRow.FirstName,
                    employeeRow.LastName,
                    employeeRow.DepartmentName,
                    managerUserIds.Contains(employeeRow.UserId) ? "Manager" : "Employee",
                    totalWorkedHours.ToString("0.##", CultureInfo.InvariantCulture),
                    (totalWorkedHours - overtimeHours).ToString("0.##", CultureInfo.InvariantCulture),
                    overtimeHours.ToString("0.##", CultureInfo.InvariantCulture),
                    employeeRow.TotalVacationDays.ToString(CultureInfo.InvariantCulture),
                    employee.CalculateRemainingVacationDays(reportDate.Year)
                        .ToString(CultureInfo.InvariantCulture)
                };
                await writer.WriteLineAsync(
                    string.Join(",", fields.Select(EscapeCsvField)));
            }
        }

        content.Position = 0;
        return new PayrollCsvExport(
            content,
            $"WorkPulse_Payroll_{reportDate:yyyy_MM}.csv");
    }

    private static string EscapeCsvField(string value)
    {
        if (!value.Contains(',') &&
            !value.Contains('"') &&
            !value.Contains('\r') &&
            !value.Contains('\n'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private sealed record PayrollEmployeeRow(
        int Id,
        string UserId,
        string Oib,
        string FirstName,
        string LastName,
        string DepartmentName,
        int TotalVacationDays);

    private sealed record PayrollWorkLogRow(
        int EmployeeId,
        DateOnly Date,
        TimeOnly StartTime,
        TimeOnly EndTime,
        int BreakDurationMinutes);

    private sealed record PayrollLeaveRow(
        int EmployeeId,
        DateOnly StartDate,
        DateOnly EndDate);
}
