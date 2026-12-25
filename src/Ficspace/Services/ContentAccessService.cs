using Ficspace.Data.Entities;

namespace Ficspace.Services;

public static class ContentAccessService
{
    public static bool CanViewFanfic(Fanfic fanfic, string? viewerUserId, bool isModerator, string? shareToken)
    {
        if (fanfic.Visibility == Visibility.Public)
            return true;

        if (isModerator || (viewerUserId is not null && fanfic.AuthorId == viewerUserId))
            return true;

        if (fanfic.Visibility == Visibility.Unlisted
            && !string.IsNullOrEmpty(fanfic.ShareToken)
            && string.Equals(fanfic.ShareToken, shareToken, StringComparison.Ordinal))
            return true;

        return false;
    }

    public static bool CanViewChapter(Fanfic fanfic, Chapter chapter, string? viewerUserId, bool isModerator, string? ficToken, string? chapterToken)
    {
        if (isModerator || (viewerUserId is not null && fanfic.AuthorId == viewerUserId))
            return true;

        if (!CanViewFanfic(fanfic, viewerUserId, isModerator, ficToken))
            return false;

        if (chapter.Visibility == Visibility.Public)
            return true;

        if (chapter.Visibility == Visibility.Unlisted
            && !string.IsNullOrEmpty(chapter.ShareToken)
            && string.Equals(chapter.ShareToken, chapterToken, StringComparison.Ordinal))
            return true;

        return false;
    }

    public static string GenerateShareToken() => Guid.NewGuid().ToString("N")[..16];

    public static string RatingBadge(ContentRating rating) => rating switch
    {
        ContentRating.All => "0+",
        ContentRating.Teen => "12+",
        ContentRating.Mature => "16+",
        ContentRating.Explicit => "18+",
        _ => "Б/Р"
    };

    public static string RatingLabel(ContentRating rating) => rating switch
    {
        ContentRating.All => "0+ Для всех",
        ContentRating.Teen => "12+ Подросткам",
        ContentRating.Mature => "16+ Старше",
        ContentRating.Explicit => "18+ Взрослый",
        _ => "Без рейтинга"
    };

    public static string StatusLabel(FanficStatus status) => status switch
    {
        FanficStatus.Draft => "Черновик",
        FanficStatus.InProgress => "В процессе",
        FanficStatus.Completed => "Завершён",
        FanficStatus.OnHiatus => "Заморожен",
        _ => status.ToString()
    };

    public static string VisibilityLabel(Visibility visibility) => visibility switch
    {
        Visibility.Public => "Публичный",
        Visibility.Unlisted => "По ссылке",
        Visibility.Private => "Приватный",
        _ => visibility.ToString()
    };
}
