using System.Text.RegularExpressions;

namespace SkillPledgeVFBJ1.Helpers;

public static class OibValidator
{
    private static readonly Regex OibPattern = new(
        "^[0-9]{11}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsValidOib(string? oib) =>
        oib is not null && OibPattern.IsMatch(oib.Trim());
}
