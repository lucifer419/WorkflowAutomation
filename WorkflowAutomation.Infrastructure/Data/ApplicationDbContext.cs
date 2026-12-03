using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using WorkflowAutomation.Domain.DTO;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;

namespace WorkflowAutomation.Infrastructure.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<PurchaseRequest> PurchaseRequests { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<RevokedToken> RevokedTokens { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<Attendance> Attendances { get; set; }
        public DbSet<PolicyDocument> PolicyDocuments { get; set; }
        public DbSet<PolicyChat> PolicyChats { get; set; }
        public DbSet<PolicyChatMessage> PolicyChatMessages { get; set; }
        public DbSet<LeaveRequest> LeaveRequests { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Attendance>().HasIndex(a => new { a.UserId, a.WorkDate });
            // At most one open session (not checked out) per user.
            modelBuilder.Entity<Attendance>().HasIndex(a => a.UserId).IsUnique().HasFilter("[CheckOutTime] IS NULL");
            // Deleting a user must not delete company policies.
            modelBuilder.Entity<PolicyDocument>().HasOne(d => d.UploadedBy).WithMany()
                .HasForeignKey(d => d.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PolicyChat>().HasIndex(c => new { c.UserId, c.UpdatedAt });
            modelBuilder.Entity<LeaveRequest>().HasIndex(l => new { l.CreatedByUserId, l.FromDate });
        }
    }
}
