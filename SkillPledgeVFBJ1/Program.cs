using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Data;
using SkillPledgeVFBJ1.Helpers;
using SkillPledgeVFBJ1.Models;
using SkillPledgeVFBJ1.Services;

var builder = WebApplication.CreateBuilder(args);
WorkPulseRules.ConfigureStandardDailyHours(
    builder.Configuration.GetValue<double?>("WorkPulse:StandardDailyHours") ?? 8.0);

// Add services to the container.
builder.Services.AddWorkPulseDatabase(builder.Configuration);
builder.Services.AddDatabaseDeveloperPageExceptionFilter();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<SeasonalThemeOptions>()
    .Bind(builder.Configuration.GetSection(SeasonalThemeOptions.SectionName))
    .Validate(
        options => options.HasValidWindow(),
        "SeasonalTheme start and end must be valid month/day values.")
    .ValidateOnStart();
builder.Services.AddSingleton<SeasonalThemeAvailability>();
builder.Services.AddScoped<IWorkLogService, WorkLogService>();
builder.Services.AddScoped<IPayrollCsvExportService, PayrollCsvExportService>();
builder.Services.AddScoped<ILeaveRequestService, LeaveRequestService>();
builder.Services.AddScoped<IDashboardQueryService, DashboardQueryService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IDashboardPreferenceService, DashboardPreferenceService>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();

builder.Services.AddDefaultIdentity<IdentityUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddUserValidator<AllowedAccountEmailUserValidator>();
builder.Services.AddScoped<IUserConfirmation<IdentityUser>, AllowlistedAccountConfirmation>();
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    if (string.Equals(
            builder.Configuration["Database:Provider"],
            "PostgreSql",
            StringComparison.OrdinalIgnoreCase))
    {
        using var developmentScope = app.Services.CreateScope();
        await DbSeeder.SeedDevelopmentDataAsync(developmentScope.ServiceProvider);
    }
    else
    {
        await DbSeeder.SeedAsync(app.Services);
    }
}

using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedConfiguredAccountsAsync(scope.ServiceProvider);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseExceptionHandler("/Home/Error");
app.UseHttpsRedirection();
app.UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();
