using System.Threading.RateLimiting;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Endpoints;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Enforce lowercase URLs across the whole app
builder.Services.Configure<RouteOptions>(options =>
{
    options.LowercaseUrls = true;
    options.LowercaseQueryStrings = true;
});

// Database (PostgreSQL)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=ficspace;Username=ficspace;Password=ficspace_dev_password";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// Identity + optional Google OAuth
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 8;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.LogoutPath = "/account/logout";
    options.AccessDeniedPath = "/account/login";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
    builder.Services.AddAuthentication().AddGoogle(options =>
    {
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
    });
}

// Options & domain services
var storageOptions = builder.Configuration.GetSection("Ficspace:Storage").Get<StorageOptions>() ?? new StorageOptions();
builder.Services.AddSingleton(storageOptions);

var powOptions = builder.Configuration.GetSection("Ficspace:Security").Get<PowOptions>() ?? new PowOptions();
builder.Services.AddSingleton(powOptions);

builder.Services.AddMemoryCache();
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("public-pages", policy =>
        policy.Expire(TimeSpan.FromSeconds(30))
              .SetVaryByQuery("*")
              .Cache());
});
builder.Services.AddSingleton<IAppSettingsService, AppSettingsService>();
builder.Services.AddSingleton<IPowService, PowService>();
builder.Services.AddSingleton<ISecuritySettingsService, SecuritySettingsService>();
builder.Services.AddSingleton<IContentRenderer, ContentRenderer>();
builder.Services.AddScoped<IScopeService, ScopeService>();
builder.Services.AddScoped<IFileStorageService, FileStorageService>();
builder.Services.AddScoped<IUserQuotaService, UserQuotaService>();

// External media HttpClient: disable auto-redirect so every hop passes SSRF checks
builder.Services.AddHttpClient("external-media", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.None
    });

// Rate limiting (aware of Cloudflare CF-Connecting-IP header)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("api", context =>
    {
        var ip = context.Request.Headers["CF-Connecting-IP"].FirstOrDefault()
                 ?? context.Connection.RemoteIpAddress?.ToString()
                 ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/studio");
    options.Conventions.AuthorizeFolder("/admin", "RequireModOrAdmin");
    options.Conventions.AuthorizePage("/account/profile");
    options.Conventions.AuthorizePage("/account/bookmarks");
    options.Conventions.AuthorizePage("/account/claims");
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("RequireModOrAdmin", policy => policy.RequireRole(Roles.Admin, Roles.Moderator))
    .AddPolicy("RequireAdmin", policy => policy.RequireRole(Roles.Admin));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseForwardedHeaders();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseOutputCache();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<BodyHashMiddleware>();

// Seed roles, scopes, starter fandoms/tags, and optional admin
if (app.Configuration.GetValue("Ficspace:ApplyMigrationsOnStartup", false) || app.Environment.IsDevelopment())
{
    try
    {
        await SeedData.InitializeAsync(app.Services, app.Configuration);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Database initialization skipped or failed during startup.");
    }
}

app.MapFicspaceEndpoints();
app.MapRazorPages();

app.Run();
