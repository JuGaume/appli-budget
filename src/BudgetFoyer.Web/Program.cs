using Microsoft.AspNetCore.DataProtection;
using System.Security.Claims;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

if (RestoreCommand.IsRestore(args))
{
    // Restore mode: no web host. Positional arguments are not passed to configuration.
    var restoreBuilder = WebApplication.CreateBuilder([]);
    return await RestoreCommand.RunAsync(args, restoreBuilder.Configuration, restoreBuilder.Environment.ContentRootPath, Console.Out);
}

var builder = WebApplication.CreateBuilder(args);

var (connectionString, databaseFile) = DatabasePath.Resolve(
    builder.Configuration.GetConnectionString("Budget")
        ?? throw new InvalidOperationException("ConnectionStrings:Budget is missing."),
    builder.Environment.ContentRootPath);

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/");
    o.Conventions.AllowAnonymousToPage("/Login");
    o.Conventions.AllowAnonymousToPage("/Setup");
    o.Conventions.AllowAnonymousToPage("/Error");
});

builder.Services.AddBudgetData(connectionString);

// Keys live next to the database (writable under systemd sandboxing) so cookies and
// antiforgery tokens survive restarts and updates. They are not part of backups.
var keysDirectory = Path.Combine(Path.GetDirectoryName(databaseFile)!, "keys");
Directory.CreateDirectory(keysDirectory);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory))
    .SetApplicationName("BudgetFoyer");

builder.Services.Configure<BackupOptions>(builder.Configuration.GetSection("Backup"));
builder.Services.PostConfigure<BackupOptions>(o =>
{
    if (string.IsNullOrEmpty(o.Passphrase))
        o.Passphrase = Environment.GetEnvironmentVariable("BUDGET_BACKUP_PASSPHRASE") ?? "";
});
builder.Services.AddHostedService<BackupHostedService>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services
    .AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequiredLength = 10;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<BudgetDbContext>()
    .AddSignInManager()
    .AddClaimsPrincipalFactory<MemberClaimsPrincipalFactory>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Login";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // LAN is plain HTTP
    o.Events.OnRedirectToLogin = async ctx =>
    {
        // Until both accounts exist, send visitors to the setup page instead.
        var users = ctx.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        var target = await users.Users.CountAsync() < 2 ? "/Setup" : ctx.RedirectUri;
        ctx.Response.Redirect(target);
    };
});

var app = builder.Build();

await InitializeDatabaseAsync(app);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => "ok").AllowAnonymous();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
return 0;

static async Task InitializeDatabaseAsync(WebApplication app)
{
    var connectionString = app.Configuration.GetConnectionString("Budget")!;
    var (_, fullPath) = DatabasePath.Resolve(connectionString, app.Environment.ContentRootPath);
    Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<BudgetDbContext>().Database.Migrate();
    await scope.ServiceProvider.GetRequiredService<BudgetRepository>().SeedCategoriesAsync();
}

public partial class Program;

/// <summary>Adds a "member" claim (A or B) to the signed-in principal.</summary>
public sealed class MemberClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("member", user.Member.ToString()));
        identity.AddClaim(new Claim("display_name", user.DisplayName));
        return identity;
    }
}
