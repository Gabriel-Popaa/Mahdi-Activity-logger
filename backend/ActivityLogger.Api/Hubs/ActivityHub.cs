using Microsoft.AspNetCore.SignalR;

namespace ActivityLogger.Api.Hubs;

/// <summary>
/// Clients connect here to receive live events. Server pushes "events" (EventDto[])
/// and "device" (Device) messages. No client-to-server methods are needed yet.
/// </summary>
public class ActivityHub : Hub
{
}
