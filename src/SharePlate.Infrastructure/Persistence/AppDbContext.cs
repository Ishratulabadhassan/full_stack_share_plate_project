using Microsoft.EntityFrameworkCore;
using SharePlate.Application.Abstractions;
using SharePlate.Domain.Entities;

namespace SharePlate.Infrastructure.Persistence;

/// <summary>EF Core context for Supabase PostgreSQL. Also acts as the Unit of Work.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<DonationRequest> DonationRequests => Set<DonationRequest>();
    public DbSet<Pickup> Pickups => Set<Pickup>();
    public DbSet<MatchSuggestion> MatchSuggestions => Set<MatchSuggestion>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<KnowledgeChunk> KnowledgeChunks => Set<KnowledgeChunk>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(200).IsRequired();
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Organization>(e =>
        {
            e.ToTable("organizations");
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne<AppUser>().WithOne().HasForeignKey<Organization>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.AcceptedFoodTypes).HasMaxLength(200);
        });

        b.Entity<Donation>(e =>
        {
            e.ToTable("donations");
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DonorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.AssignedOrganizationId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.FoodType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
        });

        b.Entity<DonationRequest>(e =>
        {
            e.ToTable("donation_requests");
            e.HasOne(x => x.Donation).WithMany().HasForeignKey(x => x.DonationId);
            e.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasIndex(x => new { x.DonationId, x.OrganizationId }).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Pickup>(e =>
        {
            e.ToTable("pickups");
            e.HasOne(x => x.Donation).WithMany().HasForeignKey(x => x.DonationId);
            e.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasIndex(x => x.DonationId).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<MatchSuggestion>(e =>
        {
            e.ToTable("match_suggestions");
            e.HasOne(x => x.Donation).WithMany().HasForeignKey(x => x.DonationId);
            e.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId);
            e.Property(x => x.Source).HasMaxLength(20);
        });

        b.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        b.Entity<KnowledgeChunk>(e =>
        {
            e.ToTable("knowledge_chunks");
            e.HasIndex(x => new { x.SourceType, x.SourceId }).IsUnique();
            e.HasIndex(x => x.OrganizationId);
            e.Property(x => x.SourceType).HasMaxLength(30);
        });
    }
}
