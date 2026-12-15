using System.ComponentModel.DataAnnotations;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.ViewModels;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class OibValidationTests
{
    [Theory]
    [InlineData("11111111111", true)]
    [InlineData(" 11111111111 ", true)]
    [InlineData("1234567890", false)]
    [InlineData("123456789012", false)]
    [InlineData("1234567890a", false)]
    [InlineData("١٢٣٤٥٦٧٨٩٠١", false)]
    public void Oib_validator_accepts_trimmed_ascii_eleven_digits(
        string value,
        bool expected)
    {
        Assert.Equal(expected, OibValidator.IsValidOib(value));
    }

    [Theory]
    [InlineData("1234567890")]
    [InlineData("123456789012")]
    public void Create_view_model_shows_the_exact_length_message_for_invalid_oib(string value)
    {
        var model = new CreateEmployeeViewModel { OIB = value };
        var results = new List<ValidationResult>();

        var isValid = Validator.TryValidateProperty(
            model.OIB,
            new ValidationContext(model) { MemberName = nameof(model.OIB) },
            results);

        Assert.False(isValid);
        Assert.Contains(
            results,
            result => result.ErrorMessage == "OIB must contain exactly 11 digits.");
    }

    [Fact]
    public void Employee_model_trims_oib_and_uses_the_same_digits_only_validation()
    {
        var employee = new Employee
        {
            UserId = "employee",
            FirstName = "Test",
            LastName = "Employee",
            OIB = " 11111111111 ",
            DepartmentId = 1
        };
        var results = new List<ValidationResult>();

        var isValid = Validator.TryValidateProperty(
            employee.OIB,
            new ValidationContext(employee) { MemberName = nameof(employee.OIB) },
            results);

        Assert.True(isValid);
        Assert.Equal("11111111111", employee.OIB);
    }
}
