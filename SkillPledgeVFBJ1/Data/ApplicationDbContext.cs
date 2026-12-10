using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SkillPledgeVFBJ1.Models;

namespace SkillPledgeVFBJ1.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<IdentityUser>(options)
    {
        public DbSet<EmployeeProfile> EmployeeProfiles => Set<EmployeeProfile>();
        public DbSet<WorkLog> WorkLogs => Set<WorkLog>();
        public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<EmployeeProfile>()
                .HasIndex(profile => profile.UserId)
                .IsUnique();
            builder.Entity<EmployeeProfile>()
                .HasIndex(profile => profile.OIB)
                .IsUnique();
            builder.Entity<EmployeeProfile>()
                .Property(profile => profile.IsManager)
                .HasDefaultValue(false);
            builder.Entity<EmployeeProfile>()
                .Property(profile => profile.TeamSize)
                .HasDefaultValue(0);
            builder.Entity<EmployeeProfile>()
                .Property(profile => profile.TotalLeaveDays)
                .HasDefaultValue(20);
            builder.Entity<EmployeeProfile>()
                .Property(profile => profile.UsedLeaveDays)
                .HasDefaultValue(0);
            builder.Entity<EmployeeProfile>()
                .HasOne(profile => profile.User)
                .WithOne()
                .HasForeignKey<EmployeeProfile>(profile => profile.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<EmployeeProfile>()
                .HasMany(profile => profile.WorkLogs)
                .WithOne(workLog => workLog.EmployeeProfile)
                .HasForeignKey(workLog => workLog.EmployeeProfileId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<EmployeeProfile>()
                .HasMany(profile => profile.LeaveRequests)
                .WithOne(leaveRequest => leaveRequest.EmployeeProfile)
                .HasForeignKey(leaveRequest => leaveRequest.EmployeeProfileId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<LeaveRequest>()
                .Property(leaveRequest => leaveRequest.Status)
                .HasConversion<string>()
                .HasDefaultValue(LeaveStatus.Pending);
        }
    }
}
