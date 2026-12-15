namespace SkillPledgeVFBJ1.Helpers;

public static class SeasonalGreetingText
{
    public static string ForName(string firstName) =>
        string.IsNullOrWhiteSpace(firstName)
            ? "Merry Christmas & Happy Holidays"
            : $"Merry Christmas & Happy Holidays, {firstName}.";
}
