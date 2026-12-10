using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<IdentityUser>(options)
    {
        public DbSet<Employee> Employees => Set<Employee>();
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
        public DbSet<WorkLog> WorkLogs => Set<WorkLog>();
        public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Employee>()
                .HasIndex(employee => employee.UserId)
                .IsUnique();
            builder.Entity<Employee>()
                .HasIndex(employee => employee.OIB)
                .IsUnique();
            builder.Entity<Employee>()
                .Property(employee => employee.IsManager)
                .HasDefaultValue(false);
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
            builder.Entity<WorkLog>()
                .Property(workLog => workLog.BreakDurationMinutes)
                .HasDefaultValue(0);
        }
    }
}
