namespace SkillPledgeVFBJ1.Services;

public interface IPayrollCsvExportService
{
    Task<PayrollCsvExport> CreateDepartmentExportAsync(
        int departmentId,
        CancellationToken cancellationToken = default);
}

public sealed record PayrollCsvExport(Stream Content, string FileName);
