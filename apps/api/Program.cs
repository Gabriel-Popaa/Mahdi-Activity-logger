using ActivityLogger.Api.Data;
using ActivityLogger.Api.Endpoints;
using ActivityLogger.Api.Hubs;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:3000"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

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
app.MapGet("/", () => Results.Redirect("/api/health"));
app.MapActivityEndpoints();
app.MapHub<ActivityHub>("/hubs/activity");

app.Run();
