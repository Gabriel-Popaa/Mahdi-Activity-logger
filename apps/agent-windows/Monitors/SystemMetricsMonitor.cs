using System.Net.NetworkInformation;
using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Samples hardware/system stats periodically and emits <c>system_metrics</c> events:
/// CPU %, memory, per-disk usage, network throughput, and — when available — GPU %, temperatures and fan speed.
/// GPU/temperature/fan come from LibreHardwareMonitor; some sensors (notably temperatures) need administrator
/// rights, so on a per-user install they may be absent. Missing sensors are simply omitted.
/// </summary>
public sealed class SystemMetricsMonitor(Recorder rec, AgentConfig config) : IDisposable
{
    private System.Threading.Timer? _timer;
    private Native.FILETIME _prevIdle, _prevKernel, _prevUser;
    private long _prevRx, _prevTx;
    private DateTime _prevNetAt;
    private readonly HardwareSensors _sensors = new();

    public void Start()
    {
        PrimeCpu();
        PrimeNet();
        var period = TimeSpan.FromSeconds(config.MetricsIntervalSeconds > 0 ? config.MetricsIntervalSeconds : 10);
        _timer = new System.Threading.Timer(_ => Sample(), null, period, period);
    }

    private void Sample()
    {
        try
        {
            var d = new Dictionary<string, object?>();
            var cpu = CpuUsage();
            if (cpu is not null) d["cpuPct"] = Math.Round(cpu.Value, 1);

            var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
            if (Native.GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            {
                double totalMb = mem.ullTotalPhys / 1048576.0, usedMb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1048576.0;
                d["memUsedPct"] = Math.Round(usedMb / totalMb * 100, 1);
                d["memUsedMb"] = (int)usedMb;
                d["memTotalMb"] = (int)totalMb;
            }

            d["disks"] = Disks();

            var (rx, tx) = NetThroughput();
            d["netRxKbps"] = Math.Round(rx, 1);
            d["netTxKbps"] = Math.Round(tx, 1);

            _sensors.Read(d); // adds gpuPct / cpuTempC / gpuTempC / fanRpm when available

            rec.Emit(new AgentEvent(EventTypes.SystemMetrics) { Detail = d });
        }
        catch (Exception ex) { Log.Write($"metrics: {ex.Message}"); }
    }

    private void PrimeCpu() => Native.GetSystemTimes(out _prevIdle, out _prevKernel, out _prevUser);

    private double? CpuUsage()
    {
        if (!Native.GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        double dIdle = idle.Value - _prevIdle.Value;
        double dKernel = kernel.Value - _prevKernel.Value;   // kernel includes idle
        double dUser = user.Value - _prevUser.Value;
        _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
        double total = dKernel + dUser;
        return total > 0 ? Math.Clamp((1 - dIdle / total) * 100, 0, 100) : null;
    }

    private static List<Dictionary<string, object?>> Disks()
    {
        var disks = new List<Dictionary<string, object?>>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed || drive.TotalSize <= 0) continue;
                double used = drive.TotalSize - drive.TotalFreeSpace;
                disks.Add(new()
                {
                    ["mount"] = drive.Name,
                    ["usedPct"] = Math.Round(used / drive.TotalSize * 100, 1),
                    ["freeGb"] = Math.Round(drive.TotalFreeSpace / 1073741824.0, 1),
                    ["totalGb"] = Math.Round(drive.TotalSize / 1073741824.0, 1),
                });
            }
            catch { /* skip a drive we can't read */ }
        }
        return disks;
    }

    private void PrimeNet() { (_prevRx, _prevTx) = NetTotals(); _prevNetAt = DateTime.UtcNow; }

    private (double rx, double tx) NetThroughput()
    {
        var (rx, tx) = NetTotals();
        var now = DateTime.UtcNow;
        double dt = (now - _prevNetAt).TotalSeconds;
        double rxKbps = dt > 0 ? (rx - _prevRx) / 1024.0 / dt : 0;
        double txKbps = dt > 0 ? (tx - _prevTx) / 1024.0 / dt : 0;
        _prevRx = rx; _prevTx = tx; _prevNetAt = now;
        return (Math.Max(0, rxKbps), Math.Max(0, txKbps));
    }

    private static (long rx, long tx) NetTotals()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var s = ni.GetIPv4Statistics();
                rx += s.BytesReceived; tx += s.BytesSent;
            }
        }
        catch { /* ignore */ }
        return (rx, tx);
    }

    public void Dispose() { _timer?.Dispose(); _sensors.Dispose(); }
}
