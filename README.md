# SkillPledgeVFBJ1

## Demo accounts and database setup

Startup provisions exactly these two demo accounts and their employee profiles when missing:

| Account | Role |
|---|---|
| `manager@workpulse.local` | Manager — Janja Katic |
| `employee@workpulse.local` | Employee — Eugen Kovac |

Set both password keys to the same requested demo password in .NET User Secrets for local Development and in Azure App Service Configuration for deployment. Do not put the password in source control or checked-in configuration:

```powershell
dotnet user-secrets set "DemoAccounts:ManagerPassword" "<requested demo password>" --project SkillPledgeVFBJ1\SkillPledgeVFBJ1.csproj
dotnet user-secrets set "DemoAccounts:EmployeePassword" "<requested demo password>" --project SkillPledgeVFBJ1\SkillPledgeVFBJ1.csproj
```

Both values are required in every environment; startup fails with a configuration error if either is missing. Azure App Service setting names are `DemoAccounts__ManagerPassword` and `DemoAccounts__EmployeePassword`; store the same requested password in both settings using the App Service secret configuration. New accounts are created with their email as username, confirmed email, and the configured password. The all-environments account bootstrap does not modify an existing user's password, username, email, or confirmation state; it only repairs missing Manager/Employee role membership and creates a missing employee profile. Development seeding additionally migrates recognized legacy demo addresses and normalizes their profile names, but never resets existing passwords. Existing accounts with an old password, a different username, or an unconfirmed email need a separately authorized correction.

Public registration is disabled. Login is restricted to `manager@workpulse.local` and `employee@workpulse.local`; other existing accounts cannot sign in or be created through the application.

On Development startup, the existing development seeder removes the specifically named legacy demo identities, including the `dev1` and `dev2` usernames, and their employee-owned work logs, leave requests, active shifts, and related notifications/preferences. It migrates the former manager and employee demo addresses to the requested addresses, keeping their existing profile and work data where possible. Unrelated database users and data are not removed. A clean seed creates only the two requested profiles, Janja Katic and Eugen Kovac, in the shared WorkPulse Demo department; it does not add sample work logs, leave requests, or other employees. Their OIB values are deterministic synthetic values; do not use these development profiles as production personnel records.

### PostgreSQL / Neon deployment

SQL Server remains the default provider for local development and existing databases. To select PostgreSQL in Azure App Service, set `Database__Provider` to `PostgreSql` and provide `DATABASE_URL` as the pooled Neon connection URL. The application converts Neon’s `postgresql://` URL to an Npgsql connection string and enforces certificate verification and channel binding. Alternatively, set `ConnectionStrings__DefaultConnection` to a standard Npgsql key/value connection string.

PostgreSQL uses a separate `PostgreSqlApplicationDbContext` and migrations in `SkillPledgeVFBJ1\Data\PostgreSqlMigrations`; the existing SQL Server migrations remain unchanged. PostgreSQL startup does not apply schema migrations in any environment. The initial PostgreSQL migration creates the full schema for a fresh branch. If a target branch already contains tables or imported data, do not apply that initial migration; first verify the schema and baseline or reconcile it. Apply migrations using a direct (non-pooled) connection only after the intended Neon branch has been confirmed.

Identity includes roles in the authentication cookie when the user signs in. If the seeder repairs a role while a user is already signed in, sign out and back in to refresh the role claim.

The default LocalDB connection is machine-local and cannot be shared by other computers. For cross-machine sign-in, configure `ConnectionStrings__DefaultConnection` on every app instance to point to the same reachable SQL Server database, and ensure the database's network access and SQL Server authentication are configured for those instances. Keep connection credentials and passwords in User Secrets, environment variables, or your deployment secret store, never in checked-in settings. Existing users and passwords are not copied between databases by the seeder.

**Fresh-database migration correction:** `20261210111801_AddWorkPulseEmployeeDomain` renames the `Employees` primary-key index, so SQL Server requires `sp_rename` object type `INDEX`, not `OBJECT`. The model also explicitly retains the 128-character Identity login/token key lengths already present in the migration snapshot. A SQL Server regression test applies all migrations to a fresh database. The existing migration source is corrected rather than adding a follow-up migration, because a follow-up could not run until the broken migration completed. Databases that already recorded this migration are not rerun by EF; no schema change is needed for them.

## Recent fixes and manual checks

- Development startup provisions only the configured Manager and Employee demo profiles and removes recognized legacy demo accounts with their owned data while preserving unrelated users and records.
- Clock-out now splits shifts at local midnight into one `WorkLog` per date, matching the existing date/start/end model. Break minutes are deducted, and shifts longer than 24 hours save only the first 24 hours with a clear warning.
- Manager leave review keeps the existing department-scoped approval, overlap and vacation-balance checks, and reviewer/time audit. The denial action is presented as **Deny**; the persisted status remains `Rejected` for compatibility.
- Payroll export writes asynchronously to a UTF-8-BOM stream, returns an explicit CSV charset and filename, and logs/report errors without exposing exception details.
- Working Hours now opens a department-scoped monthly overview for managers and the signed-in employee's own timesheet for employees.
- During the configured seasonal window, both roles see the shared “Merry Christmas & Happy Holidays” greeting and a subtle falling-snow effect. Reduced-motion preferences disable the flakes; the existing navy, orange-gold and cream palette is retained.
- Leave approvals are prioritized at the top of manager request lists and the approval dashboard remains visible while actionable requests exist, even if its widget preference is hidden. Review POST actions require the Manager role, include anti-forgery validation, and report overlap or validation errors through the shared alert UI. Approved leave changes the remaining balance; denied leave does not.
- Employee OIB validation trims surrounding whitespace and accepts exactly 11 ASCII digits without checksum validation. The same rule is on the employee create model and entity model; there is currently no employee-profile edit page or endpoint.

Manual verification checklist:

- On a second computer, point the app to the same SQL Server database and sign in with each configured account; confirm the demo profiles and shared department are present.
- Start a shift before midnight, clock out after midnight, and confirm one log per date with the requested break deducted.
- Leave a shift active for over 24 hours in a test environment, clock out, and confirm a 24-hour cap warning and cleared active shift.
- As a manager, approve and deny pending requests; verify overlap prevention, remaining leave balance, audit details, and the employee-visible status.
- Download payroll CSV, verify Croatian characters open correctly in Excel, and reload/navigate the site after the download.
- Check that manager Working Hours shows only the manager's department, and employee My Working Hours opens only their own timesheet.
- Check the seasonal greeting and snow effect for both roles; enable reduced motion and confirm the flakes stop.
- Confirm seasonal greeting/accent text is green while the navy, orange-gold and cream UI palette remains unchanged.
- As a manager, approve one request and deny another, reload both manager and employee pages, and verify persisted statuses, audit information, and that only approved annual leave reduces the employee's remaining days.
- Create an employee using an 11-digit OIB (including surrounding whitespace) and confirm it is saved trimmed; try 10- and 12-digit values and confirm the exact-length validation message.

## Optional seasonal theme

Configure the holiday window in `SkillPledgeVFBJ1/appsettings.json` under `SeasonalTheme`. The default inclusive window is December 1 through January 6; month/day ranges that cross the end of the year are supported. `Enabled` controls whether the option is available, and the server evaluates the configured dates using its local date.

The theme is opt-in and its preference is stored in the user's browser. A saved preference cannot activate it outside the configured window. The existing employee dashboard year summary is reused; no separate seasonal calculations are introduced. If browser storage is unavailable or JavaScript is disabled, the regular theme remains active.