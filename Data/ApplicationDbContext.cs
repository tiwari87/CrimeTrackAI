using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using CrimeTrackAI.Models;

namespace CrimeTrackAI.Data;

public class ApplicationDbContext : IdentityDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Citizen> Citizens { get; set; }
    public DbSet<CrimeReport> CrimeReports { get; set; }
    public DbSet<PoliceOfficer> PoliceOfficers { get; set; }
    public DbSet<Evidence> Evidences { get; set; }
    public DbSet<FIR> FIRs { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<CyberFraudReport> CyberFraudReports { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CyberFraudReport>()
            .Property(x => x.AmountLost)
            .HasPrecision(18, 2);

        // One CrimeReport has many Evidence records
        modelBuilder.Entity<Evidence>()
            .HasOne(e => e.CrimeReport)
            .WithMany(r => r.Evidences)
            .HasForeignKey(e => e.CrimeReportId)
            .OnDelete(DeleteBehavior.Restrict);

        // One Identity User has one Police Officer profile
        modelBuilder.Entity<PoliceOfficer>()
            .HasOne(p => p.User)
            .WithOne()
            .HasForeignKey<PoliceOfficer>(p => p.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // One Identity User can have only one Police Officer profile
        modelBuilder.Entity<PoliceOfficer>()
            .HasIndex(p => p.UserId)
            .IsUnique();

        // Assignment relationship: Each complaint is assigned to at most one Police Officer
        modelBuilder.Entity<CrimeReport>()
            .HasOne(c => c.AssignedPoliceOfficer)
            .WithMany()
            .HasForeignKey(c => c.AssignedPoliceOfficerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}