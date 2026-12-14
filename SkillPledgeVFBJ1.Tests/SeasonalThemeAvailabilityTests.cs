using Microsoft.Extensions.Options;
using SkillPledgeVFBJ1.Services;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class SeasonalThemeAvailabilityTests
{
    [Theory]
    [InlineData(2026, 12, 1, true)]
    [InlineData(2026, 12, 31, true)]
    [InlineData(2027, 1, 1, true)]
    [InlineData(2027, 1, 6, true)]
    [InlineData(2026, 11, 30, false)]
    [InlineData(2027, 1, 7, false)]
    public void Default_window_spans_year_end_and_includes_both_boundaries(
        int year,
        int month,
        int day,
        bool expected)
    {
        var availability = CreateAvailability();

        Assert.Equal(expected, availability.IsAvailableOn(new DateOnly(year, month, day)));
    }

    [Fact]
    public void Theme_can_be_disabled_by_application_configuration()
    {
        var availability = CreateAvailability(new SeasonalThemeOptions { Enabled = false });

        Assert.False(availability.IsAvailableOn(new DateOnly(2026, 12, 15)));
    }

    [Fact]
    public void Invalid_configured_month_day_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateAvailability(new SeasonalThemeOptions { StartMonth = 2, StartDay = 30 }));
    }

    private static SeasonalThemeAvailability CreateAvailability(
        SeasonalThemeOptions? options = null) =>
        new(Options.Create(options ?? new SeasonalThemeOptions()), TimeProvider.System);
}
