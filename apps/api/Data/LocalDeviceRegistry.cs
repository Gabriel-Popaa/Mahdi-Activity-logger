using Microsoft.EntityFrameworkCore;

namespace ActivityLogger.Api.Data;

/// <summary>
/// Remembers which device is "this machine", so local-only sources that cannot know a device id
/// (browser / VS Code extensions) can have their events attributed correctly. The agent registers
/// itself on startup via POST /api/local/device; otherwise we fall back to the most recently seen device.
/// </summary>
public sealed class LocalDeviceRegistry
{
    private string? _deviceId;

    public void Set(string deviceId) => _deviceId = deviceId;

    public async Task<string?> ResolveAsync(AppDbContext db)
    {
        if (!string.IsNullOrEmpty(_deviceId)) return _deviceId;
        _deviceId = await db.Devices.OrderByDescending(d => d.LastSeen)
            .Select(d => d.Id).FirstOrDefaultAsync();
        return _deviceId;
    }
}
