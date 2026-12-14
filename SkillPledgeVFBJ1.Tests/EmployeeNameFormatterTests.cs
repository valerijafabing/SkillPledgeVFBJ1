using SkillPledgeVFBJ1.Helpers;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class EmployeeNameFormatterTests
{
    [Theory]
    [InlineData("Mina", "Kovač", "MK")]
    [InlineData("  Mark", " O'Neil", "MO")]
    [InlineData("123", "Taylor", "1T")]
    public void Initials_always_come_from_first_and_last_name(
        string firstName,
        string lastName,
        string expected)
    {
        Assert.Equal(expected, EmployeeNameFormatter.GetInitials(firstName, lastName));
    }

    [Fact]
    public void Empty_names_use_the_generic_application_initials()
    {
        Assert.Equal("SP", EmployeeNameFormatter.GetInitials(null, " "));
    }
}
