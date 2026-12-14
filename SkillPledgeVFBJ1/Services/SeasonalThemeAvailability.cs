using Microsoft.Extensions.Options;

namespace SkillPledgeVFBJ1.Services;

public sealed class SeasonalThemeAvailability
{
    private readonly SeasonalThemeOptions _options;
    private readonly TimeProvider _timeProvider;

    public SeasonalThemeAvailability(
        IOptions<SeasonalThemeOptions> options,
        TimeProvider timeProvider)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
        if (!_options.HasValidWindow())
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "Seasonal theme start and end dates must be valid month/day values.");
        }
    }

    public bool IsAvailableNow =>
        IsAvailableOn(DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime));

    public bool IsAvailableOn(DateOnly date)
    {
        if (!_options.Enabled)
        {
            return false;
        }

        var current = date.Month * 100 + date.Day;
        var start = _options.StartMonth * 100 + _options.StartDay;
        var end = _options.EndMonth * 100 + _options.EndDay;

        return start <= end
            ? current >= start && current <= end
            : current >= start || current <= end;
    }
}
