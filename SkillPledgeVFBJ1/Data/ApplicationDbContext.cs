using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Data
{
    public class ApplicationDbContext : IdentityDbContext<IdentityUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        protected ApplicationDbContext(DbContextOptions options)
            : base(options)
        {
        }

        public DbSet<Employee> Employees => Set<Employee>();
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
        public DbSet<WorkLog> WorkLogs => Set<WorkLog>();
        public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
        public DbSet<ActiveShift> ActiveShifts => Set<ActiveShift>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<DashboardWidgetPreference> DashboardWidgetPreferences => Set<DashboardWidgetPreference>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<IdentityUserLogin<string>>()
                .Property(login => login.LoginProvider)
                .HasMaxLength(128);
            builder.Entity<IdentityUserLogin<string>>()
                .Property(login => login.ProviderKey)
                .HasMaxLength(128);
            builder.Entity<IdentityUserToken<string>>()
                .Property(token => token.LoginProvider)
                .HasMaxLength(128);
            builder.Entity<IdentityUserToken<string>>()
                .Property(token => token.Name)
                .HasMaxLength(128);

            builder.Entity<Employee>()
                .HasIndex(employee => employee.UserId)
                .IsUnique();
            builder.Entity<Employee>()
                .HasIndex(employee => new
                {
                    employee.DepartmentId,
                    employee.LastName,
                    employee.FirstName
                });
            builder.Entity<Employee>()
                .HasIndex(employee => employee.OIB)
                .IsUnique();
            builder.Entity<Employee>()
                .Property(employee => employee.OIB)
                .HasMaxLength(11);
            builder.Entity<Employee>()
                .Property(employee => employee.TeamSize)
                .HasDefaultValue(0);
            builder.Entity<Employee>()
                .Property(employee => employee.TotalVacationDays)
                .HasDefaultValue(20);
            builder.Entity<Employee>()
                .HasOne(employee => employee.User)
                .WithOne()
                .HasForeignKey<Employee>(employee => employee.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<Employee>()
                .HasMany(employee => employee.WorkLogs)
                .WithOne(workLog => workLog.Employee)
                .HasForeignKey(workLog => workLog.EmployeeId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<Employee>()
                .HasMany(employee => employee.LeaveRequests)
                .WithOne(leaveRequest => leaveRequest.Employee)
                .HasForeignKey(leaveRequest => leaveRequest.EmployeeId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<Employee>()
                .HasOne(employee => employee.Department)
                .WithMany(department => department.Employees)
                .HasForeignKey(employee => employee.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<Department>()
                .HasIndex(department => department.Name)
                .IsUnique();
            builder.Entity<LeaveType>()
                .HasIndex(leaveType => leaveType.Name)
                .IsUnique();
            builder.Entity<LeaveType>()
                .Property(leaveType => leaveType.RequiresApproval)
                .HasDefaultValue(true);
            builder.Entity<LeaveType>()
                .HasMany(leaveType => leaveType.LeaveRequests)
                .WithOne(leaveRequest => leaveRequest.LeaveType)
                .HasForeignKey(leaveRequest => leaveRequest.LeaveTypeId)
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<LeaveRequest>()
                .Property(leaveRequest => leaveRequest.Reason)
                .HasMaxLength(300);
            builder.Entity<LeaveRequest>()
                .Property(leaveRequest => leaveRequest.RejectionReason)
                .HasMaxLength(300);
            builder.Entity<LeaveRequest>()
                .Property(leaveRequest => leaveRequest.Status)
                .HasConversion<string>()
                .HasDefaultValue(LeaveStatus.Pending);
            builder.Entity<LeaveRequest>()
                .HasIndex(leaveRequest => new
                {
                    leaveRequest.EmployeeId,
                    leaveRequest.Status,
                    leaveRequest.CreatedAt
                });
            builder.Entity<LeaveRequest>()
                .HasIndex(leaveRequest => new
                {
                    leaveRequest.Status,
                    leaveRequest.StartDate,
                    leaveRequest.EndDate
                });
            builder.Entity<WorkLog>()
                .Property(workLog => workLog.BreakDurationMinutes)
                .HasDefaultValue(0);
            builder.Entity<WorkLog>()
                .HasIndex(workLog => new { workLog.EmployeeId, workLog.Date });
            builder.Entity<ActiveShift>()
                .HasKey(activeShift => activeShift.EmployeeId);
            builder.Entity<ActiveShift>()
                .Property(activeShift => activeShift.ConcurrencyToken)
                .IsConcurrencyToken();
            builder.Entity<ActiveShift>()
                .HasOne(activeShift => activeShift.Employee)
                .WithOne(employee => employee.ActiveShift)
                .HasForeignKey<ActiveShift>(activeShift => activeShift.EmployeeId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<Notification>()
                .Property(notification => notification.NotificationType)
                .HasConversion<string>()
                .HasMaxLength(40);
            builder.Entity<Notification>()
                .Property(notification => notification.IsRead)
                .HasDefaultValue(false);
            builder.Entity<Notification>()
                .HasIndex(notification => new
                {
                    notification.RecipientUserId,
                    notification.IsRead,
                    notification.CreatedAtUtc
                });
            builder.Entity<Notification>()
                .HasOne<IdentityUser>()
                .WithMany()
                .HasForeignKey(notification => notification.RecipientUserId)
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<DashboardWidgetPreference>()
                .HasKey(preference => new { preference.UserId, preference.WidgetKey });
            builder.Entity<DashboardWidgetPreference>()
                .HasOne<IdentityUser>()
                .WithMany()
                .HasForeignKey(preference => preference.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
