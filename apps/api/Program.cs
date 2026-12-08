using ActivityLogger.Api.Data;
using ActivityLogger.Api.Endpoints;
using ActivityLogger.Api.Hubs;
using ActivityLogger.Api.Services;
using Microsoft.EntityFrameworkCore;

// Content root = the folder the API runs from, so wwwroot/ (the bundled dashboard) and appsettings.json
// are found no matter which working directory the agent starts us in.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

// Local SQLite database. Defaults to:
//   macOS:   ~/Library/Application Support/ActivityLogger/activity.db
//   Windows: %LOCALAPPDATA%\ActivityLogger\activity.db
var dbPath = builder.Configuration["Database:Path"];
if (string.IsNullOrWhiteSpace(dbPath))
{
    var dir = OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support", "ActivityLogger")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ActivityLogger");
    Directory.CreateDirectory(dir);
    dbPath = Path.Combine(dir, "activity.db");
}

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddSignalR();
builder.Services.AddSingleton(new AppPaths(Path.GetDirectoryName(Path.GetFullPath(dbPath))!));
builder.Services.AddHttpClient("github", c =>
{
    c.BaseAddress = new Uri("https://api.github.com/");
    c.DefaultRequestHeaders.UserAgent.ParseAdd($"ActivityLogger/{UpdateService.CurrentVersion}");
    c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHttpClient("google", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<UpdateService>();
builder.Services.AddSingleton<AccountService>();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

builder.Services.AddSingleton<LocalDeviceRegistry>();

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:3000"];
builder.Services.AddCors(o =>
{
    o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials());
    // Browser/VS Code extensions have chrome-extension:// / vscode-webview:// origins; the API only
    // listens on localhost, so any caller is already on this machine. No credentials are used here.
    o.AddPolicy("localsources", p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    LegacyDatabase.Baseline(db, app.Logger);
    db.Database.Migrate();
    db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
}

app.Logger.LogInformation("Database: {Path}", dbPath);

app.UseCors();

// The packaged apps put the static dashboard (apps/web/out) in wwwroot/ and serve it at "/".
// In development the dashboard runs separately (`npm run dev`, port 3000).
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "", "index.html")))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
else
{
    app.MapGet("/", () => Results.Redirect("/api/health"));
}
app.MapActivityEndpoints();
app.MapLocalEndpoints();
app.MapAppEndpoints();
app.MapHub<ActivityHub>("/hubs/activity");

app.Run();
