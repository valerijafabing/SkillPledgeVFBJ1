namespace SkillPledgeVFBJ1.Helpers;

public static class EmployeeNameFormatter
{
    public static string GetInitials(string? firstName, string? lastName)
    {
        var initials = string.Concat(
            GetNameInitial(firstName),
            GetNameInitial(lastName));
        return initials.Length == 0 ? "SP" : initials;
    }

    private static string GetNameInitial(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var firstLetter = name.FirstOrDefault(char.IsLetterOrDigit);
        return firstLetter == default
            ? string.Empty
            : char.ToUpperInvariant(firstLetter).ToString();
    }
}
