# SkillPledgeVFBJ1

## Development accounts and database setup

The Development-only account seeder can provision these sign-in names:

| Account | Role |
|---|---|
| `manager@workplus.local` | Manager |
| `employee@workplus.local` | Employee |

Set a strong, unique password for each account in .NET User Secrets before the first Development startup. These examples show setting placeholders, not actual credentials:

```powershell
dotnet user-secrets set "DemoAccounts:ManagerPassword" "<choose-a-strong-password>"
dotnet user-secrets set "DemoAccounts:EmployeePassword" "<choose-a-strong-password>"
```

Without those secret values, startup warns and does not create a new account. The historical `@workpulse.test` identities are sample data without usable passwords; they are not aliases for these accounts.

The seeder uses ASP.NET Core Identity to hash passwords and will not reset the password of an account that already exists. It assigns the expected role when missing. In Development, it creates a missing profile for these two named demo accounts in a shared `WorkPulse Demo` department, using generic demo names and deterministic synthetic OIB values. Existing user and employee records are left unchanged, including an existing account's email-confirmation state. Do not use these synthetic profiles as production personnel records.

The default LocalDB connection is machine-local and cannot be shared by other computers. For cross-machine sign-in, configure `ConnectionStrings__DefaultConnection` on every app instance to point to the same reachable SQL Server database, and ensure the database's network access and SQL Server authentication are configured for those instances. Keep connection credentials and passwords in User Secrets, environment variables, or your deployment secret store, never in checked-in settings. Existing users and passwords are not copied between databases by the seeder.

**Fresh-database migration correction:** `20261210111801_AddWorkPulseEmployeeDomain` renames the `Employees` primary-key index, so SQL Server requires `sp_rename` object type `INDEX`, not `OBJECT`. The model also explicitly retains the 128-character Identity login/token key lengths already present in the migration snapshot. A SQL Server regression test applies all migrations to a fresh database. The existing migration source is corrected rather than adding a follow-up migration, because a follow-up could not run until the broken migration completed. Databases that already recorded this migration are not rerun by EF; no schema change is needed for them.

## Recent fixes and manual checks

- Development startup can safely provision the two `@workplus.local` Identity accounts and missing demo profiles using locally supplied secrets; existing passwords and profile records are left unchanged.
- Clock-out now splits shifts at local midnight into one `WorkLog` per date, matching the existing date/start/end model. Break minutes are deducted, and shifts longer than 24 hours save only the first 24 hours with a clear warning.
- Manager leave review keeps the existing department-scoped approval, overlap and vacation-balance checks, and reviewer/time audit. The denial action is presented as **Deny**; the persisted status remains `Rejected` for compatibility.
- Payroll export writes asynchronously to a UTF-8-BOM stream, returns an explicit CSV charset and filename, and logs/report errors without exposing exception details.
- Working Hours now opens a department-scoped monthly overview for managers and the signed-in employee's own timesheet for employees.
- During the configured seasonal window, both roles see the shared “Merry Christmas & Happy Holidays” greeting and a subtle falling-snow effect. Reduced-motion preferences disable the flakes; the existing navy, orange-gold and cream palette is retained.

Manual verification checklist:

- On a second computer, point the app to the same SQL Server database and sign in with each configured account; confirm the demo profiles and shared department are present.
- Start a shift before midnight, clock out after midnight, and confirm one log per date with the requested break deducted.
- Leave a shift active for over 24 hours in a test environment, clock out, and confirm a 24-hour cap warning and cleared active shift.
- As a manager, approve and deny pending requests; verify overlap prevention, remaining leave balance, audit details, and the employee-visible status.
- Download payroll CSV, verify Croatian characters open correctly in Excel, and reload/navigate the site after the download.
- Check that manager Working Hours shows only the manager's department, and employee My Working Hours opens only their own timesheet.
- Check the seasonal greeting and snow effect for both roles; enable reduced motion and confirm the flakes stop.

## Optional seasonal theme

Configure the holiday window in `SkillPledgeVFBJ1/appsettings.json` under `SeasonalTheme`. The default inclusive window is December 1 through January 6; month/day ranges that cross the end of the year are supported. `Enabled` controls whether the option is available, and the server evaluates the configured dates using its local date.

The theme is opt-in and its preference is stored in the user's browser. A saved preference cannot activate it outside the configured window. The existing employee dashboard year summary is reused; no separate seasonal calculations are introduced. If browser storage is unavailable or JavaScript is disabled, the regular theme remains active.