using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Services;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Tests;

public class QuotaAndCoAuthorTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task CoAuthor_Upload_Bills_Fanfic_Owner_And_Enforces_20Mb_Limit()
    {
        await using var db = CreateDb();
        var owner = new ApplicationUser { Id = "owner", UserName = "owner", DisplayName = "Owner" };
        var coAuthor = new ApplicationUser { Id = "coauthor", UserName = "coauthor", DisplayName = "CoAuthor" };
        db.Users.AddRange(owner, coAuthor);

        var fic = new Fanfic { Id = 1, Title = "Shared Fic", Slug = "shared-fic", AuthorId = owner.Id };
        db.Fanfics.Add(fic);
        db.FanficCoAuthors.Add(new FanficCoAuthor { FanficId = fic.Id, UserId = coAuthor.Id, CanEditChapters = true, CanManageMedia = true });

        // Existing 18 MB asset uploaded by co-author, billed to owner
        db.MediaAssets.Add(new MediaAsset
        {
            OwnerId = coAuthor.Id,
            BilledToUserId = owner.Id,
            FanficId = fic.Id,
            SizeBytes = 18L * 1024 * 1024,
            Status = MediaStatus.Ready
        });
        await db.SaveChangesAsync();

        var service = new UserQuotaService(db, new StorageOptions());

        Assert.True(await service.CanUserUploadToFanficAsync(fic.Id, coAuthor.Id, false));
        Assert.Equal(owner.Id, await service.ResolveBillingUserIdAsync(coAuthor.Id, fic.Id));

        var ownerQuota = await service.GetQuotaAsync(owner.Id);
        var coAuthorQuota = await service.GetQuotaAsync(coAuthor.Id);

        Assert.Equal(20L * 1024 * 1024, ownerQuota.LimitBytes);
        Assert.Equal(18L * 1024 * 1024, ownerQuota.UsedBytes);
        Assert.True(ownerQuota.CanFit(2L * 1024 * 1024));
        Assert.False(ownerQuota.CanFit(3L * 1024 * 1024));
        Assert.Equal(0, coAuthorQuota.UsedBytes);
    }

    [Fact]
    public async Task Disallowed_Foreign_Media_Reference_Is_Detected()
    {
        await using var db = CreateDb();
        var ownMediaId = Guid.NewGuid();
        var foreignMediaId = Guid.NewGuid();

        var fic = new Fanfic { Id = 10, Title = "My Fic", Slug = "my-fic", AuthorId = "u1" };
        db.Fanfics.Add(fic);
        db.MediaAssets.AddRange(
            new MediaAsset { Id = ownMediaId, OwnerId = "u1", BilledToUserId = "u1", FanficId = 10, Status = MediaStatus.Ready },
            new MediaAsset { Id = foreignMediaId, OwnerId = "u2", BilledToUserId = "u2", FanficId = 99, Status = MediaStatus.Ready }
        );
        await db.SaveChangesAsync();

        var service = new UserQuotaService(db, new StorageOptions());
        var content = $"![ok](/media/{ownMediaId})\n![steal](/media/{foreignMediaId})";

        var disallowed = await service.FindDisallowedMediaRefsAsync(content, fic);

        Assert.Single(disallowed);
        Assert.Equal(foreignMediaId, disallowed[0]);
    }
}
