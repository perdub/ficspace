using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Data;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (config.GetValue<bool>("Ficspace:ApplyMigrationsOnStartup") && db.Database.IsNpgsql())
        {
            await db.Database.MigrateAsync();
        }
        else if (db.Database.IsNpgsql())
        {
            // Ensure schema exists in dev/first boot if migrations haven't been generated yet
            await db.Database.EnsureCreatedAsync();
        }

        // Roles
        foreach (var roleName in new[] { Roles.User, Roles.Moderator, Roles.Admin })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
                await roleManager.CreateAsync(new IdentityRole(roleName));
        }

        // Default role scopes
        var userRole = await roleManager.FindByNameAsync(Roles.User);
        var modRole = await roleManager.FindByNameAsync(Roles.Moderator);

        if (userRole is not null)
        {
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.FandomCreate, true, 5);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.TagCreate, true, 10);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.FicCreate, true, 10);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.FicPublish, true, null);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.CommentCreate, true, 60);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.ForumCreate, true, 10);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.MessageSend, true, 50);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.MediaUpload, true, 40);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.MediaExternal, true, 15);
            await EnsureRoleScopeAsync(db, userRole.Id, Scopes.SlugClaim, true, 2);
        }

        if (modRole is not null)
        {
            await EnsureRoleScopeAsync(db, modRole.Id, Scopes.FandomCreate, true, null);
            await EnsureRoleScopeAsync(db, modRole.Id, Scopes.TagCreate, true, null);
            await EnsureRoleScopeAsync(db, modRole.Id, Scopes.ModComments, true, null);
            await EnsureRoleScopeAsync(db, modRole.Id, Scopes.ModFics, true, null);
            await EnsureRoleScopeAsync(db, modRole.Id, Scopes.ModMedia, true, null);
            await EnsureRoleScopeAsync(db, modRole.Id, Scopes.AdminSlugs, true, null);
        }

        // Seed starter fandoms
        if (!await db.Fandoms.AnyAsync())
        {
            db.Fandoms.AddRange(
                new Fandom { Name = "Ориджинал", Slug = "original", Category = "Авторское", Description = "Оригинальные вселенные и персонажи." },
                new Fandom { Name = "Научная фантастика", Slug = "sci-fi", Category = "Жанры/Общее", Description = "Космос, киберпанк, альтернативное будущее." },
                new Fandom { Name = "Фэнтези", Slug = "fantasy", Category = "Жанры/Общее", Description = "Магия, иные миры и приключения." }
            );
        }

        // Seed starter tags
        if (!await db.Tags.AnyAsync())
        {
            db.Tags.AddRange(
                new Tag { Name = "Драма", Slug = SlugService.Slugify("Драма"), Category = TagCategory.Genre },
                new Tag { Name = "Романтика", Slug = SlugService.Slugify("Романтика"), Category = TagCategory.Genre },
                new Tag { Name = "Приключения", Slug = SlugService.Slugify("Приключения"), Category = TagCategory.Genre },
                new Tag { Name = "Мистика", Slug = SlugService.Slugify("Мистика"), Category = TagCategory.Genre },
                new Tag { Name = "AU", Slug = "au", Category = TagCategory.Trope },
                new Tag { Name = "Hurt/Comfort", Slug = "hurt-comfort", Category = TagCategory.Trope },
                new Tag { Name = "Стекло", Slug = SlugService.Slugify("Стекло"), Category = TagCategory.Trope },
                new Tag { Name = "Насилие", Slug = SlugService.Slugify("Насилие"), Category = TagCategory.Warning },
                new Tag { Name = "Смерть персонажа", Slug = SlugService.Slugify("Смерть персонажа"), Category = TagCategory.Warning }
            );
        }

        // Seed key-value AppSettings defaults
        var defaultSettings = new (string Key, string Value, string Description)[]
        {
            (SettingKeys.DefaultUserQuotaBytes, "20971520", "Дефолтная квота медиа на пользователя (байт, 20 МБ)"),
            (SettingKeys.MaxImageBytes, "5242880", "Макс. размер изображения (байт, 5 МБ)"),
            (SettingKeys.MaxAudioBytes, "26214400", "Макс. размер аудио (байт, 25 МБ)"),
            (SettingKeys.ExternalCacheMaxBytes, "2147483648", "Лимит кэша внешних медиа (байт, 2 ГБ)"),
            (SettingKeys.ExternalCacheTtlDays, "7", "TTL кэша внешних медиа (дней)"),
            (SettingKeys.PowDifficulty, "1", "Базовая сложность Argon2id PoW (нули hex)"),
            (SettingKeys.PowMemoryKb, "8192", "Память Argon2id PoW (КБ)"),
            (SettingKeys.PowIterations, "2", "Итерации Argon2id PoW"),
            (SettingKeys.PowParallelism, "1", "Параллелизм Argon2id PoW"),
            (SettingKeys.RequireBodyHash, "false", "Строго требовать хеш тела запроса для JSON API"),
            (SettingKeys.GoogleClientId, "", "Google OAuth ClientId"),
            (SettingKeys.GoogleClientSecret, "", "Google OAuth ClientSecret"),
            (SettingKeys.TurnstileSiteKey, "", "Cloudflare Turnstile SiteKey"),
            (SettingKeys.TurnstileSecretKey, "", "Cloudflare Turnstile SecretKey")
        };

        foreach (var (key, value, desc) in defaultSettings)
        {
            if (!await db.AppSettings.AnyAsync(x => x.Key == key))
                db.AppSettings.Add(new AppSetting { Key = key, Value = value, Description = desc });
        }

        await db.SaveChangesAsync();

        // Optional initial admin account from env/config
        var adminEmail = config["Ficspace:SeedAdminEmail"];
        var adminPassword = config["Ficspace:SeedAdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
        {
            var admin = await userManager.FindByEmailAsync(adminEmail);
            if (admin is null)
            {
                admin = new ApplicationUser
                {
                    UserName = "admin",
                    Email = adminEmail,
                    DisplayName = "Администратор",
                    EmailConfirmed = true
                };
                var result = await userManager.CreateAsync(admin, adminPassword);
                if (result.Succeeded)
                    await userManager.AddToRoleAsync(admin, Roles.Admin);
            }
        }
    }

    private static async Task EnsureRoleScopeAsync(AppDbContext db, string roleId, string scopeKey, bool allowed, int? dailyLimit)
    {
        var exists = await db.RoleScopes.AnyAsync(x => x.RoleId == roleId && x.ScopeKey == scopeKey);
        if (!exists)
        {
            db.RoleScopes.Add(new RoleScope
            {
                RoleId = roleId,
                ScopeKey = scopeKey,
                IsAllowed = allowed,
                DailyLimit = dailyLimit
            });
        }
    }
}
