using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;

namespace SkillPledgeVFBJ1.Areas.Identity.Pages.Account;

[AllowAnonymous]
[ValidateAntiForgeryToken]
public class SetPasswordModel(
    UserManager<IdentityUser> userManager,
    ApplicationDbContext context) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public IActionResult OnGet(string email, string code)
    {
        Input.Email = email;
        Input.Code = code;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var user = await userManager.FindByEmailAsync(Input.Email);
        if (user is null ||
            user.EmailConfirmed ||
            await userManager.HasPasswordAsync(user))
        {
            return BadRequest();
        }

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        var confirmationResult = await userManager.ConfirmEmailAsync(user, Input.Code);
        if (!confirmationResult.Succeeded)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }

        var passwordResult = await userManager.AddPasswordAsync(user, Input.Password);
        if (!passwordResult.Succeeded)
        {
            await transaction.RollbackAsync();
            foreach (var error in passwordResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return Page();
        }

        await transaction.CommitAsync();
        return RedirectToPage("/Account/Login", new { area = "Identity" });
    }

    public class InputModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Code { get; set; } = string.Empty;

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
