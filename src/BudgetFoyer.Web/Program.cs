using Microsoft.AspNetCore.DataProtection;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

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

builder.Services.AddRazorPages();

builder.Services.AddBudgetData(connectionString);

// Keys live next to the database (writable under systemd sandboxing) so antiforgery
// tokens survive restarts and updates. They are not part of backups.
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
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<BackupStatus>();
builder.Services.AddHostedService<BackupHostedService>();

var app = builder.Build();

await InitializeDatabaseAsync(app);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseRouting();

// First run: until both profiles exist, every Razor Page except /Setup and /Error leads to /Setup.
// Only Razor Page endpoints are gated, so /health and static files stay reachable.
app.Use(async (context, next) =>
{
    var page = context.GetEndpoint()?.Metadata.GetMetadata<PageActionDescriptor>();
    if (page is not null && page.ViewEnginePath is not ("/Setup" or "/Error"))
    {
        var repo = context.RequestServices.GetRequiredService<BudgetRepository>();
        if ((await repo.GetProfilesAsync()).Count < 2)
        {
            context.Response.Redirect("/Setup");
            return;
        }
    }
    await next();
});

app.MapGet("/health", () => "ok");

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
