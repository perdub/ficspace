using Microsoft.AspNetCore.Identity;

namespace Ficspace.Data.Entities;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public Guid? AvatarMediaId { get; set; }
    public bool IsBanned { get; set; }
    public string? BanReason { get; set; }
    public long? StorageQuotaBytes { get; set; } // null = use global default (20 MB)
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Fanfic> Fanfics { get; set; } = [];
    public ICollection<Comment> Comments { get; set; } = [];
    public ICollection<Bookmark> Bookmarks { get; set; } = [];
    public ICollection<UserPermissionOverride> PermissionOverrides { get; set; } = [];
}

public class Fandom
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Category { get; set; } = "Другое";
    public string? CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<FanficFandom> FanficFandoms { get; set; } = [];
    public ICollection<Comment> ForumComments { get; set; } = [];
}

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public TagCategory Category { get; set; } = TagCategory.Genre;

    public ICollection<FanficTag> FanficTags { get; set; } = [];
}

public class Fanfic
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public Guid? CoverMediaId { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public ApplicationUser Author { get; set; } = null!;

    public FanficStatus Status { get; set; } = FanficStatus.Draft;
    public ContentRating Rating { get; set; } = ContentRating.All;
    public Visibility Visibility { get; set; } = Visibility.Private;
    public string? ShareToken { get; set; }
    public long ViewsCount { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<FanficFandom> FanficFandoms { get; set; } = [];
    public ICollection<FanficTag> FanficTags { get; set; } = [];
    public ICollection<FanficCoAuthor> CoAuthors { get; set; } = [];
    public ICollection<Chapter> Chapters { get; set; } = [];
    public ICollection<Comment> Comments { get; set; } = [];
    public ICollection<Bookmark> Bookmarks { get; set; } = [];
    public ICollection<MediaAsset> MediaAssets { get; set; } = [];
}

public class FanficFandom
{
    public int FanficId { get; set; }
    public Fanfic Fanfic { get; set; } = null!;
    public int FandomId { get; set; }
    public Fandom Fandom { get; set; } = null!;
}

public class FanficTag
{
    public int FanficId { get; set; }
    public Fanfic Fanfic { get; set; } = null!;
    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
}

public class FanficCoAuthor
{
    public int FanficId { get; set; }
    public Fanfic Fanfic { get; set; } = null!;
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    public bool CanEditChapters { get; set; } = true;
    public bool CanManageMedia { get; set; } = true;
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Chapter
{
    public int Id { get; set; }
    public int FanficId { get; set; }
    public Fanfic Fanfic { get; set; } = null!;

    public int OrderIndex { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string ContentRaw { get; set; } = string.Empty;
    public string ContentHtml { get; set; } = string.Empty;
    public string? AuthorNoteBefore { get; set; }
    public string? AuthorNoteAfter { get; set; }
    public int WordCount { get; set; }

    public Visibility Visibility { get; set; } = Visibility.Private;
    public string? ShareToken { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Comment> Comments { get; set; } = [];
    public ICollection<MediaAsset> MediaAssets { get; set; } = [];
}

public class Comment
{
    public int Id { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public ApplicationUser Author { get; set; } = null!;

    public int? ParentCommentId { get; set; }
    public Comment? ParentComment { get; set; }
    public ICollection<Comment> Replies { get; set; } = [];

    // Exactly one target FK must be non-null (enforced via DB CHECK constraint)
    public int? FanficId { get; set; }
    public Fanfic? Fanfic { get; set; }
    public int? ChapterId { get; set; }
    public Chapter? Chapter { get; set; }
    public string? ProfileUserId { get; set; }
    public ApplicationUser? ProfileUser { get; set; }
    public int? FandomId { get; set; }
    public Fandom? Fandom { get; set; }

    // Forum-style fields for Fandom threads
    public string? ThreadTitle { get; set; }
    public bool IsPinned { get; set; }
    public bool IsLocked { get; set; }

    public string Body { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Bookmark
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    public int FanficId { get; set; }
    public Fanfic Fanfic { get; set; } = null!;
    public BookmarkKind Kind { get; set; }
    public int? LastReadChapterId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class MediaAsset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerId { get; set; } = string.Empty;
    public ApplicationUser Owner { get; set; } = null!;

    // User whose 20 MB storage quota is charged (for fanfic media this is always Fanfic.AuthorId)
    public string BilledToUserId { get; set; } = string.Empty;
    public ApplicationUser BilledToUser { get; set; } = null!;

    public int? FanficId { get; set; }
    public Fanfic? Fanfic { get; set; }
    public int? ChapterId { get; set; }
    public Chapter? Chapter { get; set; }

    public MediaSourceType SourceType { get; set; } = MediaSourceType.Local;
    public MediaKind Kind { get; set; } = MediaKind.Image;
    public MediaStatus Status { get; set; } = MediaStatus.Ready;

    public string OriginalName { get; set; } = string.Empty;
    public string DetectedContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }

    // Local file storage key (GUID + ext inside App_Data/uploads)
    public string? StorageKey { get; set; }

    // External media metadata & cache info
    public string? ExternalUrl { get; set; }
    public string? CachedStorageKey { get; set; }
    public DateTimeOffset? CacheExpiresAt { get; set; }
    public DateTimeOffset? HeaderVerifiedAt { get; set; }
    public string? ETag { get; set; }
    public int FailCount { get; set; }
    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class RoleScope
{
    public int Id { get; set; }
    public string RoleId { get; set; } = string.Empty;
    public IdentityRole Role { get; set; } = null!;
    public string ScopeKey { get; set; } = string.Empty;
    public bool IsAllowed { get; set; } = true;
    public int? DailyLimit { get; set; }
}

public class UserPermissionOverride
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
    public string ScopeKey { get; set; } = string.Empty;
    public PermissionEffect Effect { get; set; }
    public int? CustomDailyLimit { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string? Reason { get; set; }
    public string? GrantedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ScopeUsageCounter
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string ScopeKey { get; set; } = string.Empty;
    public DateOnly WindowDate { get; set; }
    public int Count { get; set; }
}

public class VanitySlug
{
    public int Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public SlugTargetType TargetType { get; set; }
    public string TargetId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class SlugClaimRequest
{
    public int Id { get; set; }
    public string RequesterId { get; set; } = string.Empty;
    public ApplicationUser Requester { get; set; } = null!;
    public SlugTargetType TargetType { get; set; }
    public string TargetId { get; set; } = string.Empty;
    public string RequestedSlug { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public ClaimStatus Status { get; set; } = ClaimStatus.Pending;
    public string? ReviewedById { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
}

public class SecuritySettings
{
    public int Id { get; set; } = 1;
    public int PowDifficulty { get; set; } = 1;
    public int PowMemoryKb { get; set; } = 8192;
    public int PowIterations { get; set; } = 2;
    public int PowParallelism { get; set; } = 1;
    public string ChallengePaths { get; set; } = "/account/register\n/account/claims\n/api/media/upload\n/api/media/external";
    public bool RequireBodyHashHeader { get; set; }
    public long DefaultUserQuotaBytes { get; set; } = 20L * 1024 * 1024;
    public string? UpdatedById { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AppSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
