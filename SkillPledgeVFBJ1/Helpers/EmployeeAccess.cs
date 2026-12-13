using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;

namespace SkillPledgeVFBJ1.Helpers;

public sealed record EmployeeAccessProfile(string UserId, int EmployeeId, int DepartmentId);

public static class EmployeeAccess
{
    public static async Task<EmployeeAccessProfile?> GetCurrentProfileAsync(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        ClaimsPrincipal principal)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
        {
            return null;
        }

        return await context.Employees
            .AsNoTracking()
            .Where(employee =>
                employee.UserId == user.Id &&
                context.Departments.Any(department => department.Id == employee.DepartmentId))
            .Select(employee => new EmployeeAccessProfile(
                employee.UserId,
                employee.Id,
                employee.DepartmentId))
            .SingleOrDefaultAsync();
    }

    public static async Task<EmployeeAccessProfile?> GetCurrentManagerAsync(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        ClaimsPrincipal principal)
    {
        if (!principal.IsInRole("Manager"))
        {
            return null;
        }

        return await GetCurrentProfileAsync(context, userManager, principal);
    }
}
