using System.Net;
using System.Runtime.InteropServices;
using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Samples established TCP connections (via GetExtendedTcpTable) and emits a <c>network_connection</c>
/// event the first time each (app, remote host, port) appears. METADATA ONLY — which app talked to which
/// host/port; never any traffic content. Opt-in via config.CollectNetwork.
/// </summary>
public sealed class NetworkMonitor(Recorder rec, AgentConfig config) : IDisposable
{
    private System.Threading.Timer? _timer;
    private readonly Dictionary<string, DateTime> _seen = new();
    private readonly Dictionary<uint, string> _procCache = new();

    public void Start()
    {
        var period = TimeSpan.FromSeconds(config.NetworkIntervalSeconds > 0 ? config.NetworkIntervalSeconds : 30);
        _timer = new System.Threading.Timer(_ => Sample(), null, period, period);
    }

    private void Sample()
    {
        try
        {
            var now = DateTime.UtcNow;
            foreach (var key in _seen.Where(kv => (now - kv.Value).TotalSeconds > 300).Select(kv => kv.Key).ToList())
                _seen.Remove(key);

            foreach (var row in TcpTable())
            {
                if (row.state != Native.MIB_TCP_STATE_ESTAB) continue;
                var remoteIp = new IPAddress(row.remoteAddr);
                if (IPAddress.IsLoopback(remoteIp)) continue;
                int port = Port(row.remotePort);
                if (port == 0) continue;
                var app = ProcessName(row.owningPid);
                var host = remoteIp.ToString();
                var key = $"{app}|{host}|{port}";
                if (_seen.ContainsKey(key)) { _seen[key] = now; continue; }
                _seen[key] = now;

                rec.Emit(new AgentEvent(EventTypes.NetworkConnection)
                {
                    App = app,
                    Title = $"{host}:{port}",
                    Detail = new() { ["host"] = host, ["port"] = port, ["proto"] = "tcp", ["service"] = Service(port) },
                });
            }
        }
        catch (Exception ex) { Log.Write($"network: {ex.Message}"); }
    }

    private static int Port(uint netOrderPort) => ((int)(netOrderPort & 0xFF) << 8) | (int)((netOrderPort >> 8) & 0xFF);

    private string ProcessName(uint pid)
    {
        if (pid == 0) return "System";
        if (_procCache.TryGetValue(pid, out var cached)) return cached;
        string name;
        try { name = Path.GetFileNameWithoutExtension(Native.ProcessPath(pid) ?? "") is { Length: > 0 } n ? n : $"pid {pid}"; }
        catch { name = $"pid {pid}"; }
        if (_procCache.Count < 512) _procCache[pid] = name;
        return name;
    }

    private static List<Native.MIB_TCPROW_OWNER_PID> TcpTable()
    {
        var rows = new List<Native.MIB_TCPROW_OWNER_PID>();
        int size = 0;
        Native.GetExtendedTcpTable(IntPtr.Zero, ref size, false, Native.AF_INET, Native.TCP_TABLE_OWNER_PID_ALL, 0);
        if (size == 0) return rows;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (Native.GetExtendedTcpTable(buffer, ref size, false, Native.AF_INET, Native.TCP_TABLE_OWNER_PID_ALL, 0) != 0)
                return rows;
            int count = Marshal.ReadInt32(buffer);
            var rowSize = Marshal.SizeOf<Native.MIB_TCPROW_OWNER_PID>();
            var ptr = IntPtr.Add(buffer, 4);
            for (int i = 0; i < count; i++)
            {
                rows.Add(Marshal.PtrToStructure<Native.MIB_TCPROW_OWNER_PID>(ptr));
                ptr = IntPtr.Add(ptr, rowSize);
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return rows;
    }

    private static string Service(int port) => port switch
    {
        443 => "https", 80 => "http", 53 => "dns", 22 => "ssh",
        587 or 465 or 993 or 995 or 143 or 110 or 25 => "mail",
        _ => port.ToString(),
    };

    public void Dispose() => _timer?.Dispose();
}
