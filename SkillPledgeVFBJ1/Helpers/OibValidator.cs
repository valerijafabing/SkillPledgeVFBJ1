namespace SkillPledgeVFBJ1.Helpers;

public static class OibValidator
{
    public static bool IsValidOib(string oib)
    {
        if (oib is null || oib.Length != 11 || !oib.All(char.IsAsciiDigit))
        {
            return false;
        }

        var remainder = 10;
        for (var index = 0; index < 10; index++)
        {
            remainder = (remainder + oib[index] - '0') % 10;
            if (remainder == 0)
            {
                remainder = 10;
            }

            remainder = remainder * 2 % 11;
        }

        var checkDigit = (11 - remainder) % 10;
        return oib[10] - '0' == checkDigit;
    }
}
