# WorkPulse manual testing

This is a manual test plan based on the application code at `07a03a64955dd236842b5635ed07646523292d61`. It does not record tests as run; leave the **Result** and **Issue** columns blank while executing the checks.

## Automated regression tests

Run `dotnet test SkillPledgeVFBJ1.slnx` from the repository root. The xUnit suite covers domain calculations and a SQL Server concurrent-approval integration scenario. On Windows it creates and removes an isolated LocalDB database; on other systems, set `WORKPULSE_TEST_CONNECTION` to a SQL Server connection that can create and drop a temporary database.

The configured daily standard is `WorkPulse:StandardDailyHours` in `SkillPledgeVFBJ1/appsettings.json` (8 hours by default).

## How to test

Use Windows with the .NET 10 SDK and SQL Server LocalDB available. From the repository root, start the app using the Development launch profile:

```powershell
cd SkillPledgeVFBJ1
dotnet run
```

The `http` and `https` launch profiles set `ASPNETCORE_ENVIRONMENT=Development`; the app migrates the database and seeds demo data at startup only in Development. Open the URL printed by `dotnet run` (the configured profiles use `http://localhost:5119` and `https://localhost:7001`).

On a fresh or reset database, the demo accounts are:

| Account | Role | Password | Seeded profile |
|---|---|---|---|
| `manager@workpulse.local` | Manager | `Demo!2026` | Maja Kovač, Software Engineering, 25 vacation days |
| `dev1@workpulse.local` | Employee | `Demo!2026` | Dev One, Software Engineering, 22 vacation days |
| `dev2@workpulse.local` | Employee | `Demo!2026` | Dev Two, Software Engineering, 20 vacation days |

All three accounts share the Software Engineering department. Seed data includes Dev One's 10-hour work log on 2026-12-08, Dev Two's 8-hour work log on 2026-12-09, Dev One's approved annual leave for 2027-01-11 through 2027-01-13, and Dev Two's pending annual leave for 2027-02-01 through 2027-02-03. The seed dates are fixed; if they are in the past when testing, prepare equivalent future-dated data because leave submissions cannot start in the past. The example leave-request dates below assume testing around 2026-12-10; move them to future dates if necessary, preserving the stated weekday, balance, and overlap conditions.

To reset the demo database, stop the app, then from the repository root run:

```powershell
cd SkillPledgeVFBJ1
dotnet ef database drop -f
dotnet run
```

The next Development startup recreates/migrates the database and seeds the accounts and sample records again. Reset between cases that approve, reject, delete, or otherwise change seeded records.

## US1 — Register and log in

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T01 | While signed out, open **Register**. Create a new account with a valid, unused email and a valid password; then sign out if needed and log in with that account. | Registration succeeds and the new account can sign in. |  |  |
| T02 | Sign in as `dev1@workpulse.local` with `Demo!2026`, then sign out and try the same account with an incorrect password. | Correct credentials sign in; incorrect credentials are rejected and the login form displays an error. |  |  |
| T03 | Open **Register** and submit the form with all fields empty. | Required-field validation is shown; no account is created. |  |  |

## US2 — Log daily working hours and overtime

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T04 | While signed out, request `/WorkLogs/Create`, then request `/WorkLogs`. | `/WorkLogs/Create` redirects to Identity login. `/WorkLogs` has no Index action and returns not found (404), rather than redirecting to login. |  |  |
| T05 | Sign in as Dev One and create a work log on a weekday with no existing shift, for example 08:00–17:00. | The work log is saved to Dev One's profile; duration is 9 hours and overtime is 1 hour (over the 8-hour daily standard). |  |  |
| T06 | On **Log working hours**, leave the date, start time, and end time empty and submit. | Required-field validation appears and no work log is saved. |  |  |
| T07 | Submit a work log with an end time earlier than or equal to its start time. | The form is returned with an end-time validation error; no work log is saved. |  |  |
| T08 | As Dev One, try to add a shift on 2026-12-08 from 09:00 to 17:00, overlapping the seeded 08:00–18:00 shift. | The form reports the shift overlap and does not create another work log. |  |  |

## US3 — Browse employees and departments (authenticated only)

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T09 | Sign in as an employee and open `/Employees`. Filter by Software Engineering and inspect the employee cards and department selector. | The employee list is available to the signed-in user and shows matching employee profiles, department names, and the department filter. |  |  |
| T10 | On `/Employees`, search for a string that matches no name or OIB (for example `NoSuchPerson`). | The list shows “No employees found.” |  |  |
| T11 | While signed out, open `/Employees`. | The request redirects to Identity login; employee details are not shown. |  |  |

## US4 — Edit or delete my work log

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T12 | Sign in as Dev One, open the Dev One profile, and edit the seeded 2026-12-08 work log note. Save the change. | The edit succeeds and the updated note appears on Dev One's profile/dashboard. |  |  |
| T13 | As Dev One, create a spare work log, open its Delete link, confirm deletion, and revisit the profile. | The work log is deleted and no longer appears in the list. |  |  |
| T14 | Sign in as Dev One and request `/WorkLogs/Edit/{dev2-log-id}` and `/WorkLogs/Delete/{dev2-log-id}` using the ID of Dev Two's seeded work log. | Both requests are forbidden (403); Dev One cannot view or change Dev Two's work log by URL. |  |  |
| T15 | As a signed-in user, open an edit or delete URL with a nonexistent work-log ID, such as `/WorkLogs/Edit/0`. | The application returns not found (404). |  |  |

## US5 — Submit and approve leave requests with department overlap check

For approval/rejection checks, use the seeded pending Dev Two request. Run approval and rejection as separate cases, resetting the database between them. To verify the role check on the POST actions as an employee, submit `Approve` or `Reject` with a valid authenticated session and antiforgery token; those buttons are intentionally not rendered for employees.

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T16 | Sign in as Dev Two and submit an annual-vacation request for two future weekdays with no existing personal or department leave, such as 2027-03-08 through 2027-03-09. | The request is saved as Pending with 2 working days and appears in Dev Two's leave-request list. |  |  |
| T17 | On the leave-request form, leave the leave type, start date, and end date empty, then submit. | Required-field validation appears and no request is saved. |  |  |
| T18 | Submit a request for a Saturday and Sunday only, such as 2027-03-06 through 2027-03-07. | Submission is rejected with a “no working days (weekend only)” validation error. |  |  |
| T19 | As Dev One, request annual vacation from 2027-03-01 through 2027-03-31 (23 weekdays), which exceeds the seeded 2027 balance of 19 days. | Submission is rejected for insufficient annual-leave balance; no request is saved. |  |  |
| T20 | As Dev Two, request leave for 2027-01-12 through 2027-01-14, overlapping Dev One's seeded approved leave in the same department. | Submission is rejected with a department-overlap error; no request is saved. |  |  |
| T21 | Sign in as the Manager, open `/LeaveRequests`, and approve Dev Two's seeded pending request. | The request status changes to Approved and a success message is shown. |  |  |
| T22 | Reset the database; as the Manager, reject Dev Two's seeded pending request and enter a reason. | The request status, reviewer, review time, and rejection reason are saved and a success message is shown. |  |  |
| T23 | As Dev One, submit a POST to `/LeaveRequests/Approve?id={pending-request-id}` using a valid antiforgery token. | The action is forbidden (403); the request remains Pending. |  |  |
| T24 | As Dev One, submit a POST to `/LeaveRequests/Reject?id={pending-request-id}` using a valid antiforgery token. | The action is forbidden (403); the request remains Pending. |  |  |
| T25 | While signed out, request `/LeaveRequests`. | The request redirects to Identity login; leave requests are not shown. |  |  |

## US6 — Remaining vacation days progress bar

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T26 | Sign in as Dev One and inspect the leave balance on the dashboard or employee profile in 2026. | The balance is 22 of 22 days: the approved 3-day annual leave is in 2027 and does not reduce the 2026 balance. |  |  |
| T27 | Sign in as Dev Two and inspect the leave balance on the dashboard or employee profile. | The balance remains 20 of 20 days: the seeded pending annual-leave request does not reduce the balance. |  |  |
| T28 | Sign in as the Manager and inspect the leave balance. | The balance is 25 of 25 days and the progress bar shows no annual leave used. |  |  |

## US7 — Search and sort employees

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T29 | Sign in and search the employee list for `Two` or Dev Two's OIB, `22222222226`. | Dev Two is returned; nonmatching employees are excluded. |  |  |
| T30 | Sort employees by **Least vacation left**, then by **Most overtime**. | In 2026, vacation sorting places Dev Two (20 remaining) before Dev One (22) and the Manager (25); overtime sorting places Dev One (2 hours) before employees with 0 overtime. |  |  |
| T31 | Search for a value that does not match an employee's name or OIB. | The list shows “No employees found.” |  |  |
| T32 | Request `/Employees?sort=unknown`. | An unsupported sort value falls back to name sorting. |  |  |

## US8 — My WorkPulse dashboard

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T33 | Sign in as Dev One and open `/Dashboard`. | “My WorkPulse” shows Dev One's 10 net worked hours, 2 overtime hours, 22 remaining vacation days for 2026, work log, and leave requests. |  |  |
| T34 | Sign in as Dev Two and open `/Dashboard`. | The dashboard shows Dev Two's own 8-hour work log and pending leave request, not Dev One's records. |  |  |
| T35 | Sign in as the Manager and open `/Dashboard`. | The dashboard shows the Manager's 8-hour work log, 0 overtime, 25 remaining vacation days, and an empty personal leave-request list. |  |  |
| T36 | While signed out, request `/Dashboard`. | The request redirects to Identity login; dashboard data is not shown. |  |  |

## US9 — Breaks, daily overtime, and leave years

| ID | Steps | Expected result | Result | Issue |
|---|---|---|---|---|
| T37 | Log two non-overlapping shifts for one day: 08:00–13:00 and 14:00–18:00, with no breaks. | The daily total is 9 net hours, 8 regular hours, and 1 overtime hour; the daily overtime is allocated once across the rows. |  |  |
| T38 | Edit a 09:00 shift and enter a 60-minute break, then try a negative break and a break longer than the shift. | Net worked time deducts exactly 60 minutes; negative and overlong breaks are rejected. |  |  |
| T39 | Inspect the 2027 annual balance for Dev One, whose approved leave runs 2027-01-11 through 2027-01-13. | The 3 approved weekdays reduce only the 2027 balance, not the 2026 balance. |  |  |

## Stories or criteria not found in the code

- **Employee creation during registration:** Identity registration creates an Identity account, but the application has no flow that creates its associated Employee profile or assigns a department. The seeded accounts have profiles; a newly registered account cannot use employee-dependent dashboard/work-log/leave flows.
- **Standalone department browsing:** There is no department index or details route. Department information is available through the public Home-page aggregate overview, employee profiles, and the authenticated employee-list department filter; this is not a dedicated authenticated department browser.
- **`/WorkLogs` index:** `WorkLogsController` has no Index action. Use `/WorkLogs/Create` for the protected create form; requesting the controller root `/WorkLogs` does not exercise that protected action and returns 404.
