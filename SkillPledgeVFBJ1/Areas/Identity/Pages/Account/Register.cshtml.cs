using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace SkillPledgeVFBJ1.Areas.Identity.Pages.Account;

[AllowAnonymous]
[ValidateAntiForgeryToken]
public sealed class RegisterModel : PageModel
{
    public IActionResult OnGet() => NotFound();

    public IActionResult OnPost() => NotFound();
}
