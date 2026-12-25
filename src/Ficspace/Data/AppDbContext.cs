using Ficspace.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Fandom> Fandoms => Set<Fandom>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Fanfic> Fanfics => Set<Fanfic>();
    public DbSet<FanficFandom> FanficFandoms => Set<FanficFandom>();
    public DbSet<FanficTag> FanficTags => Set<FanficTag>();
    public DbSet<FanficCoAuthor> FanficCoAuthors => Set<FanficCoAuthor>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Bookmark> Bookmarks => Set<Bookmark>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<RoleScope> RoleScopes => Set<RoleScope>();
    public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<ScopeUsageCounter> ScopeUsageCounters => Set<ScopeUsageCounter>();
    public DbSet<VanitySlug> VanitySlugs => Set<VanitySlug>();
    public DbSet<SlugClaimRequest> SlugClaimRequests => Set<SlugClaimRequest>();
    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Fandom>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            e.Property(x => x.Category).HasMaxLength(60);
        });

        builder.Entity<Tag>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(80).IsRequired();
        });

        builder.Entity<Fanfic>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => new { x.Visibility, x.UpdatedAt });
            e.HasIndex(x => x.Rating);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(220).IsRequired();
            e.Property(x => x.Summary).HasMaxLength(4000);
            e.Property(x => x.ShareToken).HasMaxLength(64);
            e.HasOne(x => x.Author)
                .WithMany(u => u.Fanfics)
                .HasForeignKey(x => x.AuthorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<FanficFandom>(e =>
        {
            e.HasKey(x => new { x.FanficId, x.FandomId });
            e.HasOne(x => x.Fanfic).WithMany(f => f.FanficFandoms).HasForeignKey(x => x.FanficId);
            e.HasOne(x => x.Fandom).WithMany(f => f.FanficFandoms).HasForeignKey(x => x.FandomId);
        });

        builder.Entity<FanficTag>(e =>
        {
            e.HasKey(x => new { x.FanficId, x.TagId });
            e.HasOne(x => x.Fanfic).WithMany(f => f.FanficTags).HasForeignKey(x => x.FanficId);
            e.HasOne(x => x.Tag).WithMany(t => t.FanficTags).HasForeignKey(x => x.TagId);
        });

        builder.Entity<FanficCoAuthor>(e =>
        {
            e.HasKey(x => new { x.FanficId, x.UserId });
            e.HasOne(x => x.Fanfic).WithMany(f => f.CoAuthors).HasForeignKey(x => x.FanficId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Chapter>(e =>
        {
            e.HasIndex(x => new { x.FanficId, x.OrderIndex });
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.ShareToken).HasMaxLength(64);
            e.HasOne(x => x.Fanfic).WithMany(f => f.Chapters).HasForeignKey(x => x.FanficId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Comment>(e =>
        {
            e.Property(x => x.Body).HasMaxLength(5000).IsRequired();
            e.Property(x => x.ThreadTitle).HasMaxLength(160);
            e.HasIndex(x => new { x.FanficId, x.CreatedAt });
            e.HasIndex(x => new { x.ChapterId, x.CreatedAt });
            e.HasIndex(x => new { x.ProfileUserId, x.CreatedAt });
            e.HasIndex(x => new { x.FandomId, x.IsPinned, x.CreatedAt });

            e.HasOne(x => x.Author).WithMany(u => u.Comments).HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ParentComment).WithMany(c => c.Replies).HasForeignKey(x => x.ParentCommentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Fanfic).WithMany(f => f.Comments).HasForeignKey(x => x.FanficId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Chapter).WithMany(c => c.Comments).HasForeignKey(x => x.ChapterId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ProfileUser).WithMany().HasForeignKey(x => x.ProfileUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Fandom).WithMany(f => f.ForumComments).HasForeignKey(x => x.FandomId).OnDelete(DeleteBehavior.Cascade);

            if (Database.IsNpgsql())
            {
                e.ToTable(t => t.HasCheckConstraint(
                    "CK_Comments_SingleTarget",
                    """(CASE WHEN "FanficId" IS NOT NULL THEN 1 ELSE 0 END + CASE WHEN "ChapterId" IS NOT NULL THEN 1 ELSE 0 END + CASE WHEN "ProfileUserId" IS NOT NULL THEN 1 ELSE 0 END + CASE WHEN "FandomId" IS NOT NULL THEN 1 ELSE 0 END) = 1"""));
            }
        });

        builder.Entity<Bookmark>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.FanficId, x.Kind }).IsUnique();
            e.HasOne(x => x.User).WithMany(u => u.Bookmarks).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Fanfic).WithMany(f => f.Bookmarks).HasForeignKey(x => x.FanficId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MediaAsset>(e =>
        {
            e.HasIndex(x => new { x.OwnerId, x.CreatedAt });
            e.HasIndex(x => x.BilledToUserId);
            e.HasIndex(x => x.Status);
            e.Property(x => x.OriginalName).HasMaxLength(260);
            e.Property(x => x.DetectedContentType).HasMaxLength(120);
            e.Property(x => x.ExternalUrl).HasMaxLength(2048);
            e.Property(x => x.StorageKey).HasMaxLength(120);
            e.Property(x => x.CachedStorageKey).HasMaxLength(120);
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.BilledToUser).WithMany().HasForeignKey(x => x.BilledToUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Fanfic).WithMany(f => f.MediaAssets).HasForeignKey(x => x.FanficId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Chapter).WithMany(c => c.MediaAssets).HasForeignKey(x => x.ChapterId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<RoleScope>(e =>
        {
            e.HasIndex(x => new { x.RoleId, x.ScopeKey }).IsUnique();
            e.Property(x => x.ScopeKey).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserPermissionOverride>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ScopeKey });
            e.Property(x => x.ScopeKey).HasMaxLength(80).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasOne(x => x.User).WithMany(u => u.PermissionOverrides).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ScopeUsageCounter>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ScopeKey, x.WindowDate }).IsUnique();
            e.Property(x => x.ScopeKey).HasMaxLength(80).IsRequired();
        });

        builder.Entity<VanitySlug>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(64).IsRequired();
            e.Property(x => x.TargetId).HasMaxLength(128).IsRequired();
        });

        builder.Entity<SlugClaimRequest>(e =>
        {
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.RequestedSlug).HasMaxLength(64).IsRequired();
            e.Property(x => x.TargetId).HasMaxLength(128).IsRequired();
            e.HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AppSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.Value).HasMaxLength(4000);
            e.Property(x => x.Description).HasMaxLength(300);
        });
    }
}
