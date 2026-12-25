namespace Ficspace.Data.Entities;

public enum FanficStatus
{
    Draft = 0,
    InProgress = 1,
    Completed = 2,
    OnHiatus = 3
}

public enum ContentRating
{
    All = 0,       // 0+ Для всех
    Teen = 1,      // 12+ Подросткам
    Mature = 2,    // 16+ Старше
    Explicit = 3,  // 18+ Взрослый
    Unrated = 4    // Без рейтинга
}

public enum Visibility
{
    Public = 0,
    Unlisted = 1,
    Private = 2
}

public enum MediaSourceType
{
    Local = 0,
    External = 1
}

public enum MediaKind
{
    Image = 0,
    Audio = 1,
    Cover = 2,
    Avatar = 3
}

public enum MediaStatus
{
    Pending = 0,
    Ready = 1,
    Blocked = 2,
    Failed = 3
}

public enum BookmarkKind
{
    Like = 0,
    Reading = 1,
    PlanToRead = 2,
    Finished = 3
}

public enum PermissionEffect
{
    Allow = 0,
    Deny = 1
}

public enum SlugTargetType
{
    User = 0,
    Fanfic = 1,
    Fandom = 2
}

public enum ClaimStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public enum TagCategory
{
    Genre = 0,
    Trope = 1,
    Pairing = 2,
    Warning = 3
}
