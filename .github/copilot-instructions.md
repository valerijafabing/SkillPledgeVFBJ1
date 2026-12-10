# WorkPulse project instructions

## Stack and domain

- WorkPulse is an ASP.NET Core MVC application targeting .NET 10, using ASP.NET Core Identity, Entity Framework Core, and SQL Server LocalDB.
- Domain entities live in `SkillPledgeVFBJ1/Models/`: `Department`, `Employee`, `LeaveType`, `LeaveRequest`, and `WorkLog`.
- Prefer domain methods on entities for calculations and behavior; keep controllers focused on orchestration.
- Use English for code identifiers, comments, and user-facing UI text.

## MVC and security

- Bind forms only to dedicated ViewModels; never bind entity classes directly in forms.
- Add `[ValidateAntiForgeryToken]` to every POST action.
- Protect data-modifying endpoints with `[Authorize]`.
- Use `Forbid()` when the authenticated user lacks ownership or the required role.
- Use `AsNoTracking()` for read-only EF Core queries.

## Persistence

- Configure relationships, indexes, defaults, and delete behavior explicitly in `ApplicationDbContext`.
- Preserve existing migration history; add migrations rather than editing applied migrations.
- Restrict deletion of referenced departments, leave types, and Identity users; employee-owned work logs and leave requests cascade on employee deletion.
