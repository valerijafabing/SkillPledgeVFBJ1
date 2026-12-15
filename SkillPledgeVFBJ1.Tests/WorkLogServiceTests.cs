using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class WorkLogServiceTests
{
    [Fact]
    public async Task Clock_in_persists_active_shift_and_prevents_duplicates()
    {
        var options = CreateOptions();
        await SeedEmployeeAsync(options);
        var startedAt = new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

        await using (var context = new ApplicationDbContext(options))
        {
            var service = CreateService(context, startedAt);

            Assert.Equal(ClockInResult.Started, await service.ClockInAsync(1));
            Assert.Equal(ClockInResult.AlreadyActive, await service.ClockInAsync(1));
        }

        await using var reloadedContext = new ApplicationDbContext(options);
        var reloadedService = CreateService(reloadedContext, startedAt.AddHours(1));
        var activeShift = await reloadedService.GetActiveShiftAsync(1);

        Assert.NotNull(activeShift);
        Assert.Equal(startedAt, activeShift.StartedAtUtc);
    }

    [Fact]
    public async Task Repeated_clock_out_creates_only_one_work_log()
    {
        var options = CreateOptions();
        await SeedActiveShiftAsync(
            options,
            employeeId: 1,
            startedAtUtc: new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero));

        await using var context = new ApplicationDbContext(options);
        var service = CreateService(
            context,
            new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(ClockOutResult.Saved, await service.ClockOutAsync(1, 0));
        Assert.Equal(ClockOutResult.NoActiveShift, await service.ClockOutAsync(1, 0));
        Assert.Equal(1, await context.WorkLogs.CountAsync());
        Assert.False(await context.ActiveShifts.AnyAsync());
    }

    [Fact]
    public async Task Clock_out_after_one_minute_preserves_second_precision()
    {
        var options = CreateOptions();
        var localStart = new DateTime(2026, 1, 15, 9, 0, 45, DateTimeKind.Unspecified)
            .AddMilliseconds(500);
        var startedAtUtc = ToUtc(localStart);
        var endedAtUtc = startedAtUtc.AddMinutes(1).AddMilliseconds(250);
        await SeedActiveShiftAsync(options, 1, startedAtUtc);

        await using var context = new ApplicationDbContext(options);
        var service = CreateService(context, endedAtUtc);

        Assert.Equal(ClockOutResult.Saved, await service.ClockOutAsync(1, 0));

        var savedWorkLog = await context.WorkLogs.SingleAsync();
        var localEnd = TimeZoneInfo.ConvertTime(
            endedAtUtc,
            TimeZoneInfo.Local).DateTime;
        Assert.Equal(TimeOnly.FromDateTime(localStart), savedWorkLog.StartTime);
        Assert.Equal(TimeOnly.FromDateTime(localEnd), savedWorkLog.EndTime);
        Assert.Equal(
            TimeSpan.FromMinutes(1).Add(TimeSpan.FromMilliseconds(250)),
            savedWorkLog.EndTime - savedWorkLog.StartTime);
    }

    [Fact]
    public async Task Clock_out_rejects_same_day_shift_that_dst_cannot_represent_as_local_times()
    {
        var options = CreateOptions();
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var localStart = new DateTime(2026, 3, 8, 1, 59, 30, DateTimeKind.Unspecified);
        var startedAtUtc = new DateTimeOffset(
            TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone));
        var endedAtUtc = startedAtUtc.AddMinutes(2);
        await SeedActiveShiftAsync(options, 1, startedAtUtc);

        await using var context = new ApplicationDbContext(options);
        var service = new WorkLogService(
            context,
            new FixedTimeProvider(endedAtUtc, timeZone),
            NullLogger<WorkLogService>.Instance);

        Assert.Equal(ClockOutResult.InvalidLocalTimeRange, await service.ClockOutAsync(1, 0));
        Assert.True(await context.ActiveShifts.AnyAsync());
        Assert.Empty(await context.WorkLogs.ToListAsync());
    }

    [Fact]
    public async Task Invalid_clock_out_keeps_the_active_shift()
    {
        var options = CreateOptions();
        await SeedActiveShiftAsync(
            options,
            employeeId: 1,
            startedAtUtc: new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero));

        await using var context = new ApplicationDbContext(options);
        var service = CreateService(
            context,
            new DateTimeOffset(2026, 12, 13, 8, 30, 0, TimeSpan.Zero));

        Assert.Equal(ClockOutResult.BreakExceedsDuration, await service.ClockOutAsync(1, 31));
        Assert.True(await context.ActiveShifts.AnyAsync());
        Assert.Empty(await context.WorkLogs.ToListAsync());
    }

    [Fact]
    public async Task Clock_out_splits_overnight_shifts_and_subtracts_the_break()
    {
        var options = CreateOptions();
        var localStart = new DateTime(2026, 12, 13, 23, 30, 0, DateTimeKind.Unspecified);
        var localEnd = localStart.AddHours(1);
        await SeedActiveShiftAsync(
            options,
            employeeId: 1,
            startedAtUtc: ToUtc(localStart));

        await using var context = new ApplicationDbContext(options);
        var service = CreateService(context, ToUtc(localEnd));

        Assert.Equal(ClockOutResult.Saved, await service.ClockOutAsync(1, 15));

        var workLogs = await context.WorkLogs.OrderBy(log => log.Date).ToListAsync();
        Assert.Equal(2, workLogs.Count);
        Assert.Equal(new DateOnly(2026, 12, 13), workLogs[0].Date);
        Assert.Equal(new TimeOnly(23, 30), workLogs[0].StartTime);
        Assert.Equal(TimeOnly.MaxValue, workLogs[0].EndTime);
        Assert.Equal(15, workLogs[0].BreakDurationMinutes);
        Assert.Equal(new DateOnly(2026, 12, 14), workLogs[1].Date);
        Assert.Equal(TimeOnly.MinValue, workLogs[1].StartTime);
        Assert.Equal(new TimeOnly(0, 30), workLogs[1].EndTime);
        Assert.Equal(0, workLogs[1].BreakDurationMinutes);
        Assert.Equal(0.75, workLogs.Sum(log => log.CalculateDurationHours()), 3);
        Assert.False(await context.ActiveShifts.AnyAsync());
    }

    [Fact]
    public async Task Clock_out_caps_shifts_over_24_hours_and_clears_active_state()
    {
        var options = CreateOptions();
        var localStart = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Unspecified);
        var localEnd = localStart.AddHours(30);
        await SeedActiveShiftAsync(options, 1, ToUtc(localStart));

        await using var context = new ApplicationDbContext(options);
        var service = CreateService(context, ToUtc(localEnd));

        Assert.Equal(
            ClockOutResult.SavedWithDurationCap,
            await service.ClockOutAsync(1, 60));

        var workLogs = await context.WorkLogs.OrderBy(log => log.Date).ToListAsync();
        Assert.Equal(2, workLogs.Count);
        Assert.Equal(60, workLogs.Sum(log => log.BreakDurationMinutes));
        Assert.Equal(23, workLogs.Sum(log => log.CalculateDurationHours()), 3);
        Assert.False(await context.ActiveShifts.AnyAsync());
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"WorkLogServiceTests_{Guid.NewGuid():N}")
            .Options;

    private static async Task SeedEmployeeAsync(
        DbContextOptions<ApplicationDbContext> options)
    {
        await using var context = new ApplicationDbContext(options);
        context.Departments.Add(new Department
        {
            Id = 1,
            Name = "Test",
            Code = "TST"
        });
        context.Users.Add(new IdentityUser
        {
            Id = "test-user",
            UserName = "test-user",
            NormalizedUserName = "TEST-USER"
        });
        context.Employees.Add(new Employee
        {
            Id = 1,
            UserId = "test-user",
            FirstName = "Test",
            LastName = "Employee",
            OIB = "12345678901",
            DepartmentId = 1
        });
        await context.SaveChangesAsync();
    }

    private static async Task SeedActiveShiftAsync(
        DbContextOptions<ApplicationDbContext> options,
        int employeeId,
        DateTimeOffset startedAtUtc)
    {
        await using var context = new ApplicationDbContext(options);
        await SeedEmployeeAsync(options);
        context.ActiveShifts.Add(new ActiveShift
        {
            EmployeeId = employeeId,
            StartedAtUtc = startedAtUtc
        });
        await context.SaveChangesAsync();
    }

    private static WorkLogService CreateService(
        ApplicationDbContext context,
        DateTimeOffset utcNow) =>
        new(context, new FixedTimeProvider(utcNow), NullLogger<WorkLogService>.Instance);

    private static DateTimeOffset ToUtc(DateTime localDateTime) =>
        new DateTimeOffset(
            localDateTime,
            TimeZoneInfo.Local.GetUtcOffset(localDateTime)).ToUniversalTime();

    private sealed class FixedTimeProvider(
        DateTimeOffset utcNow,
        TimeZoneInfo? localTimeZone = null) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        public override TimeZoneInfo LocalTimeZone => localTimeZone ?? base.LocalTimeZone;
    }
}
