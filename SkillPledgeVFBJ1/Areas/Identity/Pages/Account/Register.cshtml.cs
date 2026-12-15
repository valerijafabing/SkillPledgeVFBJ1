using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Areas.Identity.Pages.Account;

[AllowAnonymous]
[ValidateAntiForgeryToken]
public class RegisterModel(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager,
    RoleManager<IdentityRole> roleManager) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public IReadOnlyList<SelectListItem> Departments { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadDepartmentsAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        Input.FirstName = Input.FirstName?.Trim() ?? string.Empty;
        Input.LastName = Input.LastName?.Trim() ?? string.Empty;
        Input.Email = Input.Email?.Trim() ?? string.Empty;
        Input.OIB = Input.OIB?.Trim() ?? string.Empty;

        if (!ModelState.IsValid)
        {
            return await ReturnToPageAsync(cancellationToken);
        }

        if (!OibValidator.IsValidOib(Input.OIB))
        {
            ModelState.AddModelError("Input.OIB", "Enter an OIB containing exactly 11 digits.");
        }

        if (!await context.Departments
                .AsNoTracking()
                .AnyAsync(department => department.Id == Input.DepartmentId, cancellationToken))
        {
            ModelState.AddModelError("Input.DepartmentId", "Select a valid department.");
        }

        if (await userManager.FindByEmailAsync(Input.Email) is not null)
        {
            ModelState.AddModelError("Input.Email", "An account with this email already exists.");
        }

        if (await context.Employees
                .AsNoTracking()
                .AnyAsync(employee => employee.OIB == Input.OIB, cancellationToken))
        {
            ModelState.AddModelError("Input.OIB", "An employee with this OIB already exists.");
        }

        if (!ModelState.IsValid)
        {
            return await ReturnToPageAsync(cancellationToken);
        }

        if (!await roleManager.RoleExistsAsync("Employee"))
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole("Employee"));
            if (!roleResult.Succeeded && !await roleManager.RoleExistsAsync("Employee"))
            {
                AddIdentityErrors(roleResult);
                return await ReturnToPageAsync(cancellationToken);
            }
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var user = new IdentityUser
        {
            UserName = Input.Email,
            Email = Input.Email
        };
        var createResult = await userManager.CreateAsync(user, Input.Password);
        if (!createResult.Succeeded)
        {
            AddIdentityErrors(createResult);
            return await ReturnToPageAsync(cancellationToken);
        }

        var roleAssignmentResult = await userManager.AddToRoleAsync(user, "Employee");
        if (!roleAssignmentResult.Succeeded)
        {
            AddIdentityErrors(roleAssignmentResult);
            return await ReturnToPageAsync(cancellationToken);
        }

        context.Employees.Add(new Employee
        {
            UserId = user.Id,
            FirstName = Input.FirstName,
            LastName = Input.LastName,
            OIB = Input.OIB,
            DepartmentId = Input.DepartmentId
        });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        TempData["StatusMessage"] = "Account created. You can now sign in.";
        return RedirectToPage("/Account/Login", new { area = "Identity" });
    }

    private async Task<IActionResult> ReturnToPageAsync(CancellationToken cancellationToken)
    {
        await LoadDepartmentsAsync(cancellationToken);
        return Page();
    }

    private async Task LoadDepartmentsAsync(CancellationToken cancellationToken)
    {
        Departments = await context.Departments
            .AsNoTracking()
            .OrderBy(department => department.Name)
            .Select(department => new SelectListItem
            {
                Value = department.Id.ToString(),
                Text = department.Name
            })
            .ToListAsync(cancellationToken);
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }

    public sealed class InputModel
    {
        private string _oib = string.Empty;

        [Required]
        [StringLength(60)]
        [Display(Name = "First name")]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [StringLength(60)]
        [Display(Name = "Last name")]
        public string LastName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [RegularExpression("^[0-9]{11}$", ErrorMessage = "OIB must contain exactly 11 digits.")]
        public string OIB
        {
            get => _oib;
            set => _oib = value?.Trim() ?? string.Empty;
        }

        [Range(1, int.MaxValue)]
        [Display(Name = "Department")]
        public int DepartmentId { get; set; }

        [Required]
        [StringLength(100, MinimumLength = 8)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [Compare(nameof(Password))]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
