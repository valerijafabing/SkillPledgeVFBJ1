# WorkPulse testing

## Automated regression tests

Run the test suite from the repository root:

```powershell
dotnet test SkillPledgeVFBJ1.Tests\SkillPledgeVFBJ1.Tests.csproj
```

SQL Server integration tests use a unique temporary database per test and remove only that database afterward. On Windows they use LocalDB; on other systems set `WORKPULSE_TEST_CONNECTION` to a SQL Server connection permitted to create and drop temporary test catalogs. Do not point test or reset commands at a production or shared database.

## Development setup

Set both password keys to the same locally supplied demo password in .NET User Secrets:

```powershell
dotnet user-secrets set "DemoAccounts:ManagerPassword" "<requested demo password>" --project SkillPledgeVFBJ1\SkillPledgeVFBJ1.csproj
dotnet user-secrets set "DemoAccounts:EmployeePassword" "<requested demo password>" --project SkillPledgeVFBJ1\SkillPledgeVFBJ1.csproj
```

The secret is intentionally not stored in source control or checked-in configuration. Development startup migrates the configured database and reconciles the two allowed accounts and profiles. A clean database receives only Janja Katic (`manager@workpulse.local`, Manager) and Eugen Kovac (`employee@workpulse.local`, Employee), with no seeded work logs or leave requests. Other email addresses are denied at sign-in and account creation; public self-registration returns not found.

On Development startup, specifically named legacy demo identities, including users with the `dev1` and `dev2` usernames, and their employee-owned data are removed. Former development account addresses are migrated to the two allowed addresses when those target accounts do not yet exist. Unrelated accounts and records are retained. The seeder does not drop or recreate the configured database.

To run the application locally, configure its Development connection string to a disposable development database, then:

```powershell
cd SkillPledgeVFBJ1
dotnet run
```

## Manual checks

| ID | Steps | Expected result |
|---|---|---|
| T01 | Start with a clean Development database and inspect the employee directory. | Exactly two profiles appear: Janja Katic as Manager and Eugen Kovac as Employee. |
| T02 | Sign in with each allowed email and the locally configured demo password. | Both accounts sign in with their expected role and matching employee profile. |
| T03 | Attempt sign-in with any other email, including an existing unconfirmed account. | Sign-in is rejected. |
| T04 | Request `/Identity/Account/Register` with GET and POST. | Both requests return not found and create no account or employee profile. |
| T05 | Restart Development with a database containing the former sample identities and data. | Named legacy sample accounts and their dependent employee data are removed; unrelated users and employee records remain. |
| T06 | Try creating a manager-provisioned employee with an email other than the two allowed addresses. | Identity rejects the account and no employee profile is created. |
