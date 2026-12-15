using Microsoft.AspNetCore.Identity;

namespace SkillPledgeVFBJ1.Helpers;

public static class DemoAccountEmailPolicy
{
    public const string ManagerEmail = "manager@workpulse.local";
    public const string EmployeeEmail = "employee@workpulse.local";

    public static bool IsAllowed(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var normalizedEmail = email.Trim();
        return string.Equals(normalizedEmail, ManagerEmail, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(normalizedEmail, EmployeeEmail, StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanSignIn(IdentityUser user) =>
        user.EmailConfirmed && IsAllowed(user.Email);
}

public sealed class AllowedAccountEmailUserValidator : IUserValidator<IdentityUser>
{
    public Task<IdentityResult> ValidateAsync(
        UserManager<IdentityUser> manager,
        IdentityUser user)
    {
        if (DemoAccountEmailPolicy.IsAllowed(user.Email))
        {
            return Task.FromResult(IdentityResult.Success);
        }

        return Task.FromResult(IdentityResult.Failed(new IdentityError
        {
            Code = "EmailNotAllowed",
            Description = "Only the configured manager and employee accounts are allowed."
        }));
    }
}

public sealed class AllowlistedAccountConfirmation : IUserConfirmation<IdentityUser>
{
    public Task<bool> IsConfirmedAsync(UserManager<IdentityUser> manager, IdentityUser user) =>
        Task.FromResult(DemoAccountEmailPolicy.CanSignIn(user));
}
