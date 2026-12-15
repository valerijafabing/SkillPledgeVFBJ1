using System.Security.Claims;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkillPledgeVFBJ1.Controllers;
using SkillPledgeVFBJ1.Areas.Identity.Pages.Account;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;
using SkillPledgeVFBJ1.ViewModels;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class AuthorizationRegressionTests
{
    [Fact]
    public void Leave_review_actions_require_manager_post_and_antiforgery()
    {
        foreach (var actionName in new[] { nameof(LeaveRequestsController.Approve), nameof(LeaveRequestsController.Deny) })
        {
            var action = typeof(LeaveRequestsController).GetMethod(actionName);

            Assert.NotNull(action);
            Assert.Equal(
                "Manager",
                Assert.Single(action!.GetCustomAttributes<AuthorizeAttribute>()).Roles);
            Assert.NotEmpty(action.GetCustomAttributes<HttpPostAttribute>());
            Assert.NotEmpty(action.GetCustomAttributes<ValidateAntiForgeryTokenAttribute>());
        }
    }

    [Fact]
    public async Task Employee_cannot_view_another_employees_profile()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(fixture.EmployeeUser);

        var result = await controller.Details(fixture.OtherEmployee.Id);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Employee_cannot_access_another_employees_work_log()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateWorkLogsController(fixture.EmployeeUser);

        var result = await controller.Delete(fixture.OtherWorkLog.Id);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Employee_cannot_approve_leave()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateLeaveRequestsController(fixture.EmployeeUser);

        var result = await controller.Approve(fixture.PendingExternalRequest.Id);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Public_registration_is_disabled_and_does_not_create_users_or_profiles()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var registration = new RegisterModel();
        var initialUserCount = await fixture.Context.Users.CountAsync();
        var initialEmployeeCount = await fixture.Context.Employees.CountAsync();

        Assert.IsType<NotFoundResult>(registration.OnGet());
        Assert.IsType<NotFoundResult>(registration.OnPost());
        Assert.Equal(initialUserCount, await fixture.Context.Users.CountAsync());
        Assert.Equal(initialEmployeeCount, await fixture.Context.Employees.CountAsync());
    }

    [Fact]
    public async Task Only_configured_demo_addresses_are_valid_for_login()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        Assert.True(DemoAccountEmailPolicy.IsAllowed("manager@workpulse.local"));
        Assert.True(DemoAccountEmailPolicy.IsAllowed("employee@workpulse.local"));
        Assert.True(DemoAccountEmailPolicy.IsAllowed("  MANAGER@WORKPULSE.LOCAL "));
        Assert.False(DemoAccountEmailPolicy.IsAllowed("luka.babic@workpulse.test"));
        Assert.False(DemoAccountEmailPolicy.IsAllowed("someone@example.test"));
        Assert.False(DemoAccountEmailPolicy.IsAllowed(null));
        Assert.True(DemoAccountEmailPolicy.CanSignIn(new IdentityUser
        {
            Email = "manager@workpulse.local",
            EmailConfirmed = true
        }));
        Assert.False(DemoAccountEmailPolicy.CanSignIn(new IdentityUser
        {
            Email = "manager@workpulse.local",
            EmailConfirmed = false
        }));
        Assert.False(DemoAccountEmailPolicy.CanSignIn(new IdentityUser
        {
            Email = "someone@example.test",
            EmailConfirmed = true
        }));

        var validator = new AllowedAccountEmailUserValidator();
        Assert.True((await validator.ValidateAsync(
            fixture.UserManager,
            new IdentityUser { Email = "manager@workpulse.local" })).Succeeded);
        Assert.False((await validator.ValidateAsync(
            fixture.UserManager,
            new IdentityUser { Email = "someone@example.test" })).Succeeded);
    }

    [Fact]
    public async Task Identity_password_sign_in_check_accepts_only_the_two_demo_accounts()
    {
        const string password = "DemoTestPass9!";
        const string unlistedEmail = "someone@example.test";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase($"DemoAccountSignIn_{Guid.NewGuid():N}"));
        services.AddDefaultIdentity<IdentityUser>(options =>
            {
                options.SignIn.RequireConfirmedAccount = true;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddUserValidator<AllowedAccountEmailUserValidator>();
        services.AddScoped<IUserConfirmation<IdentityUser>, AllowlistedAccountConfirmation>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var signInManager = scope.ServiceProvider.GetRequiredService<SignInManager<IdentityUser>>();
        var allowedUsers = new List<IdentityUser>();

        foreach (var email in new[]
                 {
                     DemoAccountEmailPolicy.ManagerEmail,
                     DemoAccountEmailPolicy.EmployeeEmail
                 })
        {
            var user = new IdentityUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };
            var createResult = await userManager.CreateAsync(user, password);
            Assert.True(
                createResult.Succeeded,
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
            allowedUsers.Add(user);
        }

        var rejectedNewUser = await userManager.CreateAsync(
            new IdentityUser
            {
                UserName = unlistedEmail,
                Email = unlistedEmail,
                EmailConfirmed = true
            },
            password);
        Assert.False(rejectedNewUser.Succeeded);
        Assert.Contains(rejectedNewUser.Errors, error => error.Code == "EmailNotAllowed");

        var existingUnlistedUser = new IdentityUser
        {
            UserName = unlistedEmail,
            Email = unlistedEmail,
            EmailConfirmed = true
        };
        existingUnlistedUser.NormalizedUserName =
            userManager.NormalizeName(existingUnlistedUser.UserName);
        existingUnlistedUser.NormalizedEmail =
            userManager.NormalizeEmail(existingUnlistedUser.Email);
        existingUnlistedUser.PasswordHash =
            userManager.PasswordHasher.HashPassword(existingUnlistedUser, password);
        context.Users.Add(existingUnlistedUser);
        await context.SaveChangesAsync();

        foreach (var user in allowedUsers)
        {
            var result = await signInManager.CheckPasswordSignInAsync(
                user,
                password,
                lockoutOnFailure: false);
            Assert.True(result.Succeeded);
        }

        var unlistedSignIn = await signInManager.CheckPasswordSignInAsync(
            existingUnlistedUser,
            password,
            lockoutOnFailure: false);
        Assert.True(unlistedSignIn.IsNotAllowed);
    }

    [Fact]
    public async Task Manager_cannot_view_employee_from_another_department()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(fixture.ManagerUser);

        var result = await controller.Details(fixture.OtherEmployee.Id);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Manager_cannot_approve_another_departments_request()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateLeaveRequestsController(fixture.ManagerUser);

        var result = await controller.Approve(fixture.PendingExternalRequest.Id);

        Assert.IsType<NotFoundResult>(result);
        Assert.Equal(LeaveStatus.Pending, fixture.PendingExternalRequest.Status);
    }

    [Fact]
    public async Task Manager_cannot_reject_request_with_blank_reason()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var annualLeave = await fixture.Context.LeaveTypes.SingleAsync();
        var startDate = DateOnly.FromDateTime(DateTime.Today).AddDays(20);
        while (startDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            startDate = startDate.AddDays(1);
        }

        var ownDepartmentRequest = new LeaveRequest
        {
            EmployeeId = fixture.Employee.Id,
            LeaveTypeId = annualLeave.Id,
            StartDate = startDate,
            EndDate = startDate.AddDays(2),
            WorkingDaysCount = LeaveRequest.CalculateWorkingDays(startDate, startDate.AddDays(2)),
            Status = LeaveStatus.Pending
        };
        fixture.Context.LeaveRequests.Add(ownDepartmentRequest);
        await fixture.Context.SaveChangesAsync();
        var controller = fixture.CreateLeaveRequestsController(fixture.ManagerUser);

        var result = Assert.IsType<RedirectToActionResult>(
            await controller.Deny(new LeaveReviewViewModel
            {
                Id = ownDepartmentRequest.Id,
                RejectionReason = "   "
            }));

        Assert.Equal(nameof(LeaveRequestsController.Index), result.ActionName);
        Assert.Equal(
            "A rejection reason of 1 to 300 characters is required.",
            controller.TempData["ErrorMessage"]);
        Assert.Equal(LeaveStatus.Pending, ownDepartmentRequest.Status);
    }

    [Fact]
    public async Task Manager_cannot_view_or_edit_another_departments_work_log()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateWorkLogsController(fixture.ManagerUser);

        var getResult = await controller.Edit(fixture.OtherWorkLog.Id);
        var postResult = await controller.Edit(new WorkLogFormViewModel
        {
            Id = fixture.OtherWorkLog.Id
        });

        Assert.IsType<NotFoundResult>(getResult);
        Assert.IsType<NotFoundResult>(postResult);
        Assert.Equal(new TimeOnly(8, 0), fixture.OtherWorkLog.StartTime);
    }

    [Fact]
    public async Task Manager_can_edit_employee_work_log_in_own_department()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var workLog = new WorkLog
        {
            EmployeeId = fixture.Employee.Id,
            Date = DateOnly.FromDateTime(DateTime.Today),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(16, 0)
        };
        fixture.Context.WorkLogs.Add(workLog);
        await fixture.Context.SaveChangesAsync();
        var controller = fixture.CreateWorkLogsController(fixture.ManagerUser);

        var result = Assert.IsType<RedirectToActionResult>(
            await controller.Edit(new WorkLogFormViewModel
            {
                Id = workLog.Id,
                Date = workLog.Date,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(17, 0),
                BreakDurationMinutes = 30,
                Note = "Corrected by manager"
            }));

        Assert.Equal("Employees", result.ControllerName);
        Assert.Equal("Details", result.ActionName);
        Assert.Equal(fixture.Employee.Id, result.RouteValues!["id"]);
        Assert.Equal(new TimeOnly(9, 0), workLog.StartTime);
        Assert.Equal(new TimeOnly(17, 0), workLog.EndTime);
        Assert.Equal(30, workLog.BreakDurationMinutes);
        Assert.Equal("Corrected by manager", workLog.Note);
    }

    [Fact]
    public async Task Manager_cannot_select_another_departments_leave_calendar()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateLeaveRequestsController(fixture.ManagerUser);

        var result = await controller.LeaveCalendar(
            year: null,
            month: null,
            departmentId: fixture.OtherDepartment.Id);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Manager_calendar_modes_filter_leave_types_and_keep_overlap_warnings()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var annualLeave = await fixture.Context.LeaveTypes.SingleAsync();
        var personalLeave = new LeaveType
        {
            Name = "Personal leave",
            DeductsFromVacation = false
        };
        fixture.Context.LeaveTypes.Add(personalLeave);
        await fixture.Context.SaveChangesAsync();

        var managerEmployeeId = await fixture.Context.Employees
            .Where(employee => employee.UserId == fixture.ManagerUser.Id)
            .Select(employee => employee.Id)
            .SingleAsync();
        var date = DateOnly.FromDateTime(DateTime.Today);
        fixture.Context.LeaveRequests.AddRange(
            new LeaveRequest
            {
                EmployeeId = fixture.Employee.Id,
                LeaveTypeId = annualLeave.Id,
                StartDate = date,
                EndDate = date,
                WorkingDaysCount = 1,
                Status = LeaveStatus.Pending
            },
            new LeaveRequest
            {
                EmployeeId = managerEmployeeId,
                LeaveTypeId = personalLeave.Id,
                StartDate = date,
                EndDate = date,
                WorkingDaysCount = 1,
                Status = LeaveStatus.Approved
            });
        await fixture.Context.SaveChangesAsync();

        var controller = fixture.CreateLeaveRequestsController(fixture.ManagerUser);
        var weekResult = Assert.IsType<ViewResult>(await controller.LeaveCalendar(
            year: null,
            month: null,
            departmentId: null,
            view: "week",
            selectedDate: date));
        var weekModel = Assert.IsType<LeaveCalendarViewModel>(weekResult.Model);
        Assert.Equal("week", weekModel.ViewMode);
        Assert.Contains(weekModel.Requests, request => request.LeaveTypeId == annualLeave.Id);
        Assert.Contains(weekModel.Requests, request => request.LeaveTypeId == personalLeave.Id);

        var filteredResult = Assert.IsType<ViewResult>(await controller.LeaveCalendar(
            year: null,
            month: null,
            departmentId: null,
            view: "list",
            selectedDate: date,
            leaveTypeId: annualLeave.Id));
        var filteredModel = Assert.IsType<LeaveCalendarViewModel>(filteredResult.Model);
        var filteredRequest = Assert.Single(filteredModel.Requests);
        Assert.Equal(annualLeave.Id, filteredRequest.LeaveTypeId);
        Assert.True(filteredRequest.HasDepartmentOverlap);
        Assert.Contains(
            fixture.EngineeringDepartment.Name,
            filteredModel.Days.Single(day => day.Date == date).OverlapDepartments);
    }

    [Fact]
    public async Task Manager_employee_creation_lists_departments_and_defaults_to_own()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(fixture.ManagerUser);

        var result = Assert.IsType<ViewResult>(await controller.Create());
        var model = Assert.IsType<CreateEmployeeViewModel>(result.Model);
        var departments = Assert.IsAssignableFrom<IEnumerable<SelectListItem>>(
            controller.ViewData["Departments"]);

        Assert.Equal(fixture.EngineeringDepartment.Id, model.DepartmentId);
        Assert.Contains(departments, department =>
            department.Value == fixture.EngineeringDepartment.Id.ToString());
        Assert.Contains(departments, department =>
            department.Value == fixture.OtherDepartment.Id.ToString());
    }

    [Fact]
    public async Task Manager_payroll_export_excludes_other_departments()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(fixture.ManagerUser);

        var result = Assert.IsType<FileStreamResult>(await controller.ExportPayrollCsv());
        Assert.Equal("text/csv; charset=utf-8", result.ContentType);
        Assert.Matches(@"^WorkPulse_Payroll_\d{4}_\d{2}\.csv$", result.FileDownloadName);
        var fileContents = Assert.IsType<MemoryStream>(result.FileStream).ToArray();
        Assert.Equal(
            Encoding.UTF8.GetPreamble(),
            fileContents[..Encoding.UTF8.GetPreamble().Length]);
        var csv = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetString(fileContents, Encoding.UTF8.GetPreamble().Length,
                fileContents.Length - Encoding.UTF8.GetPreamble().Length);
        var rows = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            "OIB,FirstName,LastName,Department,Role,TotalWorkedHours,RegularHours,OvertimeHours,TotalVacationDays,RemainingVacationDays",
            rows[0]);
        Assert.Contains(rows, row =>
            row.StartsWith($"{fixture.Employee.OIB},Sample,Employee,Engineering,Employee,", StringComparison.Ordinal));
        Assert.DoesNotContain(fixture.OtherEmployee.OIB, csv);
    }

    [Fact]
    public async Task Manager_payroll_export_returns_a_safe_server_error_when_generation_fails()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(
            fixture.ManagerUser,
            new FailingPayrollCsvExportService());

        var result = Assert.IsType<ObjectResult>(await controller.ExportPayrollCsv());
        var problem = Assert.IsType<ProblemDetails>(result.Value);

        Assert.Equal(StatusCodes.Status500InternalServerError, result.StatusCode);
        Assert.Equal(
            "The payroll file could not be generated. Please try again.",
            problem.Detail);
        Assert.DoesNotContain("database secret", problem.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Manager_working_hours_are_scoped_to_the_managers_department()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        fixture.Context.WorkLogs.Add(new WorkLog
        {
            EmployeeId = fixture.Employee.Id,
            Date = today,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(17, 0),
            BreakDurationMinutes = 60
        });
        await fixture.Context.SaveChangesAsync();

        var controller = fixture.CreateEmployeesController(fixture.ManagerUser);
        var result = Assert.IsType<ViewResult>(await controller.WorkingHours());
        var model = Assert.IsType<DepartmentWorkingHoursViewModel>(result.Model);

        var log = Assert.Single(model.WorkLogs);
        Assert.Equal("Sample Employee", log.EmployeeName);
        Assert.Equal(7, log.RegularHours);
        Assert.Equal(0, log.OvertimeHours);
        Assert.Equal(7, model.TotalRegularHours);
        Assert.Equal(0, model.TotalOvertimeHours);
    }

    [Fact]
    public async Task Employee_working_hours_redirect_to_their_own_timesheet()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateDashboardController(fixture.EmployeeUser);

        var result = Assert.IsType<RedirectToActionResult>(
            await controller.WorkingHours(year: 2026, month: 4));

        Assert.Equal("Timesheet", result.ActionName);
        Assert.Equal("Employees", result.ControllerName);
        Assert.Equal(fixture.Employee.Id, result.RouteValues!["id"]);
        Assert.Equal(2026, result.RouteValues["year"]);
        Assert.Equal(4, result.RouteValues["month"]);
    }

    [Fact]
    public async Task Manager_can_clock_in_view_own_clock_and_clock_out_to_manager_dashboard()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var managerEmployeeId = await fixture.Context.Employees
            .Where(employee => employee.UserId == fixture.ManagerUser.Id)
            .Select(employee => employee.Id)
            .SingleAsync();
        var clockController = fixture.CreateDashboardController(fixture.ManagerUser);

        var clockInResult = Assert.IsType<RedirectToActionResult>(
            await clockController.ClockIn());
        Assert.Equal("Home", clockInResult.ControllerName);
        Assert.Equal("Index", clockInResult.ActionName);

        var activeShift = await fixture.Context.ActiveShifts
            .SingleAsync(shift => shift.EmployeeId == managerEmployeeId);
        var homeController = fixture.CreateHomeController(fixture.ManagerUser);
        var homeResult = Assert.IsType<ViewResult>(await homeController.Index());
        var model = Assert.IsType<ManagerDashboardViewModel>(homeResult.Model);
        Assert.True(model.ShiftClock.IsActive);
        Assert.Equal(
            activeShift.StartedAtUtc.ToUnixTimeMilliseconds(),
            model.ShiftClock.StartedAtUnixMilliseconds);

        activeShift.StartedAtUtc = TimeProvider.System.GetUtcNow().AddMinutes(-2);
        await fixture.Context.SaveChangesAsync();
        var clockOutResult = Assert.IsType<RedirectToActionResult>(
            await clockController.ClockOut(new DashboardClockOutViewModel()));

        Assert.Equal("Home", clockOutResult.ControllerName);
        Assert.Equal("Index", clockOutResult.ActionName);
        Assert.False(await fixture.Context.ActiveShifts.AnyAsync(
            shift => shift.EmployeeId == managerEmployeeId));
        Assert.True(await fixture.Context.WorkLogs.AnyAsync(
            workLog => workLog.EmployeeId == managerEmployeeId));
    }

    [Fact]
    public async Task Employee_can_clock_in_and_clock_out_after_one_minute()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var clockController = fixture.CreateDashboardController(fixture.EmployeeUser);

        var clockInResult = Assert.IsType<RedirectToActionResult>(
            await clockController.ClockIn());
        Assert.Null(clockInResult.ControllerName);
        Assert.Equal("Index", clockInResult.ActionName);

        var activeShift = await fixture.Context.ActiveShifts
            .SingleAsync(shift => shift.EmployeeId == fixture.Employee.Id);
        activeShift.StartedAtUtc = TimeProvider.System.GetUtcNow().AddMinutes(-2);
        await fixture.Context.SaveChangesAsync();

        var clockOutResult = Assert.IsType<RedirectToActionResult>(
            await clockController.ClockOut(new DashboardClockOutViewModel()));

        Assert.Null(clockOutResult.ControllerName);
        Assert.Equal("Index", clockOutResult.ActionName);
        Assert.False(await fixture.Context.ActiveShifts.AnyAsync(
            shift => shift.EmployeeId == fixture.Employee.Id));
        Assert.True(await fixture.Context.WorkLogs.AnyAsync(
            workLog => workLog.EmployeeId == fixture.Employee.Id));
    }

    [Fact]
    public async Task Manager_home_dashboard_shows_only_the_authenticated_managers_department()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateHomeController(fixture.ManagerUser);

        var result = Assert.IsType<ViewResult>(await controller.Index());
        var model = Assert.IsType<ManagerDashboardViewModel>(result.Model);

        Assert.Equal("Engineering", model.DepartmentName);
        Assert.Equal(2, model.EmployeeCount);
        Assert.DoesNotContain(model.Employees, employee => employee.Id == fixture.OtherEmployee.Id);
        Assert.DoesNotContain(
            model.PendingLeaveApprovals,
            request => request.Id == fixture.PendingExternalRequest.Id);
    }

    [Fact]
    public async Task Employee_directory_paginates_department_results()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var additionalEmployees = new List<Employee>();
        for (var index = 0; index < 13; index++)
        {
            var user = await fixture.CreateUserAsync($"directory-{index}");
            additionalEmployees.Add(new Employee
            {
                UserId = user.Id,
                FirstName = $"Employee{index:D2}",
                LastName = "Directory",
                OIB = index.ToString("D11"),
                DepartmentId = fixture.EngineeringDepartment.Id
            });
        }

        fixture.Context.Employees.AddRange(additionalEmployees);
        await fixture.Context.SaveChangesAsync();

        var employeeService = fixture.ServiceProvider.GetRequiredService<IEmployeeService>();
        var firstPage = await employeeService.GetDirectoryAsync(
            fixture.EngineeringDepartment.Id,
            search: null,
            sort: "name",
            page: 1);
        var secondPage = await employeeService.GetDirectoryAsync(
            fixture.EngineeringDepartment.Id,
            search: null,
            sort: "name",
            page: 2);

        Assert.Equal(15, firstPage.TotalCount);
        Assert.Equal(12, firstPage.Items.Count);
        Assert.Equal(3, secondPage.Items.Count);
        Assert.Empty(firstPage.Items.Select(item => item.Id)
            .Intersect(secondPage.Items.Select(item => item.Id)));
    }

    [Fact]
    public async Task Employee_dashboard_uses_server_config_and_profile_name_for_seasonal_greeting()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var availability = new SeasonalThemeAvailability(
            Options.Create(new SeasonalThemeOptions()),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero)));
        var controller = fixture.CreateDashboardController(fixture.EmployeeUser, availability);

        var result = Assert.IsType<ViewResult>(await controller.Index());
        var model = Assert.IsType<DashboardViewModel>(result.Model);

        Assert.NotNull(model.SeasonalGreeting);
        Assert.Equal(
            "Merry Christmas & Happy Holidays, Sample.",
            SeasonalGreetingText.ForName(model.SeasonalGreeting.FirstName));
        Assert.Equal("Here's your December overview.", model.SeasonalGreeting.SupportingText);
    }

    [Fact]
    public async Task Employee_dashboard_omits_seasonal_greeting_outside_configured_window()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var localNoon = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Unspecified);
        var availability = new SeasonalThemeAvailability(
            Options.Create(new SeasonalThemeOptions()),
            new FixedTimeProvider(new DateTimeOffset(
                localNoon,
                TimeZoneInfo.Local.GetUtcOffset(localNoon))));
        var controller = fixture.CreateDashboardController(fixture.EmployeeUser, availability);

        var result = Assert.IsType<ViewResult>(await controller.Index());
        var model = Assert.IsType<DashboardViewModel>(result.Model);

        Assert.Null(model.SeasonalGreeting);
    }

    [Fact]
    public async Task User_without_employee_profile_cannot_open_employee_dashboard()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var unprovisionedUser = await fixture.CreateUserAsync("unprovisioned");
        var controller = fixture.CreateDashboardController(unprovisionedUser);

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Manager_can_provision_in_another_department_without_gaining_read_access()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(fixture.ManagerUser);
        var model = new CreateEmployeeViewModel
        {
            FirstName = "New",
            LastName = "Employee",
            Email = "new.employee@example.test",
            OIB = " 11111111111 ",
            TotalVacationDays = 24,
            DepartmentId = fixture.OtherDepartment.Id
        };

        var result = Assert.IsType<ViewResult>(await controller.Create(model));
        Assert.Equal("Provisioned", result.ViewName);
        Assert.StartsWith(
            "/Identity/Account/SetPassword?",
            Assert.IsType<EmployeeProvisionedViewModel>(result.Model).SetupUrl);

        var provisionedUser = await fixture.UserManager.FindByEmailAsync(model.Email);
        Assert.NotNull(provisionedUser);
        Assert.Null(provisionedUser.PasswordHash);
        Assert.False(provisionedUser.EmailConfirmed);
        Assert.True(await fixture.UserManager.IsInRoleAsync(provisionedUser, "Employee"));
        Assert.False(await fixture.UserManager.IsInRoleAsync(provisionedUser, "Manager"));
        var provisionedEmployee = await fixture.Context.Employees
            .SingleAsync(employee => employee.UserId == provisionedUser.Id);
        Assert.Equal(fixture.OtherDepartment.Id, provisionedEmployee.DepartmentId);
        Assert.Equal("11111111111", provisionedEmployee.OIB);
        Assert.Equal(model.TotalVacationDays, provisionedEmployee.TotalVacationDays);
        Assert.DoesNotContain("Manager", fixture.PropertiesOf(model));
        Assert.IsType<NotFoundResult>(
            await controller.Details(provisionedEmployee.Id));

        var setupLink = Assert.IsType<EmployeeProvisionedViewModel>(result.Model).SetupUrl;
        var queryString = QueryHelpers.ParseQuery(setupLink[(setupLink.IndexOf('?') + 1)..]);
        var setupPage = new SetPasswordModel(fixture.UserManager, fixture.Context)
        {
            Input = new SetPasswordModel.InputModel
            {
                Email = model.Email,
                Code = queryString["code"]!,
                Password = "SecurePass!234",
                ConfirmPassword = "SecurePass!234"
            }
        };
        var setupResult = await setupPage.OnPostAsync();

        Assert.IsType<RedirectToPageResult>(setupResult);
        var activatedUser = await fixture.UserManager.FindByIdAsync(provisionedUser.Id);
        Assert.NotNull(activatedUser);
        Assert.True(activatedUser.EmailConfirmed);
        Assert.True(await fixture.UserManager.HasPasswordAsync(activatedUser));
    }

    [Fact]
    public async Task Manager_cannot_provision_employee_with_unknown_department_id()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var controller = fixture.CreateEmployeesController(fixture.ManagerUser);
        var model = new CreateEmployeeViewModel
        {
            FirstName = "New",
            LastName = "Employee",
            Email = "unknown.department@example.test",
            OIB = "22222222222",
            DepartmentId = int.MaxValue
        };

        var result = Assert.IsType<ViewResult>(await controller.Create(model));

        Assert.Contains(nameof(model.DepartmentId), controller.ModelState.Keys);
        Assert.Null(await fixture.UserManager.FindByEmailAsync(model.Email));
    }

    [Fact]
    public async Task Manager_without_a_valid_employee_profile_is_denied_manager_operations()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var unprovisionedManager = await fixture.CreateUserAsync("manager-without-profile");
        await fixture.UserManager.AddToRoleAsync(unprovisionedManager, "Manager");
        var controller = fixture.CreateEmployeesController(unprovisionedManager);

        var result = await controller.ExportPayrollCsv();

        Assert.IsType<ForbidResult>(result);
    }

    private sealed class AuthFixture : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly AsyncServiceScope _scope;

        private AuthFixture(ServiceProvider provider, AsyncServiceScope scope)
        {
            _provider = provider;
            _scope = scope;
            Context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            UserManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            RoleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        }

        public ApplicationDbContext Context { get; }
        public UserManager<IdentityUser> UserManager { get; }
        public RoleManager<IdentityRole> RoleManager { get; }
        public IServiceProvider ServiceProvider => _scope.ServiceProvider;
        public Department EngineeringDepartment { get; private set; } = null!;
        public Department OtherDepartment { get; private set; } = null!;
        public IdentityUser ManagerUser { get; private set; } = null!;
        public IdentityUser EmployeeUser { get; private set; } = null!;
        public IdentityUser OtherUser { get; private set; } = null!;
        public Employee Employee { get; private set; } = null!;
        public Employee OtherEmployee { get; private set; } = null!;
        public WorkLog OtherWorkLog { get; private set; } = null!;
        public LeaveRequest PendingExternalRequest { get; private set; } = null!;

        public static async Task<AuthFixture> CreateAsync()
        {
            var services = new ServiceCollection();
            var databaseName = $"AuthorizationTests_{Guid.NewGuid():N}";
            services.AddLogging();
            services.AddDataProtection();
            services.AddSingleton(TimeProvider.System);
            services.AddScoped<IWorkLogService, WorkLogService>();
            services.AddScoped<ILeaveRequestService, LeaveRequestService>();
            services.AddScoped<IDashboardQueryService, DashboardQueryService>();
            services.AddScoped<IDashboardPreferenceService, DashboardPreferenceService>();
            services.AddScoped<IEmployeeService, EmployeeService>();
            services.AddScoped<IPayrollCsvExportService, PayrollCsvExportService>();
            services.AddControllersWithViews();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(databaseName)
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
            services.AddIdentityCore<IdentityUser>()
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();

            var provider = services.BuildServiceProvider();
            var scope = provider.CreateAsyncScope();
            var fixture = new AuthFixture(provider, scope);
            await fixture.SeedAsync();
            return fixture;
        }

        public async Task<IdentityUser> CreateUserAsync(string prefix)
        {
            var email = $"{prefix}@example.test";
            var user = new IdentityUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };
            var result = await UserManager.CreateAsync(user);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
            return user;
        }

        public EmployeesController CreateEmployeesController(
            IdentityUser user,
            IPayrollCsvExportService? payrollService = null)
        {
            var controller = new EmployeesController(
                Context,
                UserManager,
                _scope.ServiceProvider.GetRequiredService<IEmployeeService>(),
                payrollService ??
                    _scope.ServiceProvider.GetRequiredService<IPayrollCsvExportService>(),
                NullLogger<EmployeesController>.Instance);
            ConfigureController(controller, user, "Employees");
            return controller;
        }

        public WorkLogsController CreateWorkLogsController(IdentityUser user)
        {
            var controller = new WorkLogsController(
                Context,
                UserManager,
                _scope.ServiceProvider.GetRequiredService<IWorkLogService>());
            ConfigureController(controller, user, "WorkLogs");
            return controller;
        }

        public LeaveRequestsController CreateLeaveRequestsController(IdentityUser user)
        {
            var controller = new LeaveRequestsController(
                Context,
                UserManager,
                _scope.ServiceProvider.GetRequiredService<ILeaveRequestService>());
            ConfigureController(controller, user, "LeaveRequests");
            controller.TempData = new TempDataDictionary(
                controller.HttpContext,
                new TestTempDataProvider());
            return controller;
        }

        public DashboardController CreateDashboardController(
            IdentityUser user,
            SeasonalThemeAvailability? seasonalThemeAvailability = null)
        {
            var controller = new DashboardController(
                Context,
                UserManager,
                _scope.ServiceProvider.GetRequiredService<IWorkLogService>(),
                _scope.ServiceProvider.GetRequiredService<IDashboardQueryService>(),
                _scope.ServiceProvider.GetRequiredService<IDashboardPreferenceService>(),
                TimeProvider.System,
                seasonalThemeAvailability ?? new SeasonalThemeAvailability(
                    Options.Create(new SeasonalThemeOptions()),
                    TimeProvider.System));
            ConfigureController(controller, user, "Dashboard");
            controller.TempData = new TempDataDictionary(
                controller.HttpContext,
                new TestTempDataProvider());
            return controller;
        }

        public HomeController CreateHomeController(IdentityUser user)
        {
            var controller = new HomeController(
                Context,
                UserManager,
                _scope.ServiceProvider.GetRequiredService<IDashboardQueryService>(),
                _scope.ServiceProvider.GetRequiredService<IDashboardPreferenceService>());
            ConfigureController(controller, user, "Home");
            controller.TempData = new TempDataDictionary(
                controller.HttpContext,
                new TestTempDataProvider());
            return controller;
        }

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await _provider.DisposeAsync();
        }

        private async Task SeedAsync()
        {
            var managerRole = new IdentityRole("Manager");
            var employeeRole = new IdentityRole("Employee");
            Assert.True((await RoleManager.CreateAsync(managerRole)).Succeeded);
            Assert.True((await RoleManager.CreateAsync(employeeRole)).Succeeded);

            ManagerUser = await CreateUserAsync("manager");
            EmployeeUser = await CreateUserAsync("employee");
            OtherUser = await CreateUserAsync("external");
            Assert.True((await UserManager.AddToRoleAsync(ManagerUser, "Manager")).Succeeded);
            Assert.True((await UserManager.AddToRoleAsync(EmployeeUser, "Employee")).Succeeded);
            Assert.True((await UserManager.AddToRoleAsync(OtherUser, "Employee")).Succeeded);

            EngineeringDepartment = new Department { Name = "Engineering", Code = "ENG" };
            OtherDepartment = new Department { Name = "Finance", Code = "FIN" };
            Context.Departments.AddRange(EngineeringDepartment, OtherDepartment);
            await Context.SaveChangesAsync();

            var managerEmployee = CreateEmployee(
                ManagerUser.Id,
                "Manager",
                "User",
                "48392017460",
                EngineeringDepartment.Id);
            Employee = CreateEmployee(
                EmployeeUser.Id,
                "Sample",
                "Employee",
                "72613590826",
                EngineeringDepartment.Id);
            OtherEmployee = CreateEmployee(
                OtherUser.Id,
                "External",
                "Employee",
                "29465018376",
                OtherDepartment.Id);
            Context.Employees.AddRange(managerEmployee, Employee, OtherEmployee);
            await Context.SaveChangesAsync();

            OtherWorkLog = new WorkLog
            {
                EmployeeId = OtherEmployee.Id,
                Date = DateOnly.FromDateTime(DateTime.Today),
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(16, 0)
            };
            var leaveType = new LeaveType
            {
                Name = "Annual leave",
                DeductsFromVacation = true
            };
            Context.WorkLogs.Add(OtherWorkLog);
            Context.LeaveTypes.Add(leaveType);
            await Context.SaveChangesAsync();
            PendingExternalRequest = new LeaveRequest
            {
                EmployeeId = OtherEmployee.Id,
                LeaveTypeId = leaveType.Id,
                StartDate = DateOnly.FromDateTime(DateTime.Today).AddDays(20),
                EndDate = DateOnly.FromDateTime(DateTime.Today).AddDays(22),
                WorkingDaysCount = 3,
                Status = LeaveStatus.Pending
            };
            Context.LeaveRequests.Add(PendingExternalRequest);
            await Context.SaveChangesAsync();
        }

        private void ConfigureController(Controller controller, IdentityUser user, string controllerName)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName ?? user.Email ?? user.Id)
            };
            if (user.Id == ManagerUser?.Id)
            {
                claims.Add(new Claim(ClaimTypes.Role, "Manager"));
            }
            else if (user.Id == EmployeeUser?.Id || user.Id == OtherUser?.Id)
            {
                claims.Add(new Claim(ClaimTypes.Role, "Employee"));
            }

            var identity = new ClaimsIdentity(claims, "regression-test");
            var httpContext = new DefaultHttpContext
            {
                RequestServices = _scope.ServiceProvider,
                User = new ClaimsPrincipal(identity)
            };
            var actionContext = new ActionContext(
                httpContext,
                new RouteData(),
                new ControllerActionDescriptor
                {
                    ControllerName = controllerName,
                    ActionName = "Test"
                });
            controller.ControllerContext = new ControllerContext(actionContext);
        }

        private static Employee CreateEmployee(
            string userId,
            string firstName,
            string lastName,
            string oib,
            int departmentId)
        {
            return new Employee
            {
                UserId = userId,
                FirstName = firstName,
                LastName = lastName,
                OIB = oib,
                DepartmentId = departmentId
            };
        }

        public IReadOnlyCollection<string> PropertiesOf(CreateEmployeeViewModel model) =>
            model.GetType().GetProperties().Select(property => property.Name).ToArray();
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) =>
            new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }

    private sealed class FailingPayrollCsvExportService : IPayrollCsvExportService
    {
        public Task<PayrollCsvExport> CreateDepartmentExportAsync(
            int departmentId,
            CancellationToken cancellationToken = default) =>
            Task.FromException<PayrollCsvExport>(
                new InvalidOperationException("database secret details"));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
