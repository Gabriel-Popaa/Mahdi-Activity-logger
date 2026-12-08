using LibreHardwareMonitor.Hardware;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Reads GPU load, temperatures and fan speed via LibreHardwareMonitor. Everything is best-effort and
/// fully guarded: if the driver cannot be opened (e.g. no administrator rights on a per-user install)
/// or a sensor is missing, the corresponding field is simply left out. Used only on Windows.
/// </summary>
public sealed class HardwareSensors : IDisposable
{
    private Computer? _computer;
    private bool _tried;
    private readonly UpdateVisitor _visitor = new();

    private Computer? Instance()
    {
        if (_tried) return _computer;
        _tried = true;
        try
        {
            var c = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true };
            c.Open();
            _computer = c;
        }
        catch { _computer = null; }
        return _computer;
    }

    /// <summary>Adds gpuPct / cpuTempC / gpuTempC / fanRpm to <paramref name="d"/> when the sensors exist.</summary>
    public void Read(Dictionary<string, object?> d)
    {
        var computer = Instance();
        if (computer is null) return;
        try
        {
            computer.Accept(_visitor);
            double? gpuLoad = null, gpuTemp = null, cpuTemp = null, fan = null;

            foreach (var hw in computer.Hardware)
            {
                bool isGpu = hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;
                bool isCpu = hw.HardwareType == HardwareType.Cpu;
                foreach (var s in hw.Sensors)
                {
                    if (s.Value is not float v) continue;
                    switch (s.SensorType)
                    {
                        case SensorType.Load when isGpu && s.Name.Contains("Core"):
                            gpuLoad = Math.Max(gpuLoad ?? 0, v); break;
                        case SensorType.Temperature when isGpu:
                            gpuTemp = Math.Max(gpuTemp ?? 0, v); break;
                        case SensorType.Temperature when isCpu && (s.Name.Contains("Package") || s.Name.Contains("Tctl") || s.Name.Contains("Core")):
                            cpuTemp = Math.Max(cpuTemp ?? 0, v); break;
                        case SensorType.Fan:
                            fan = Math.Max(fan ?? 0, v); break;
                    }
                }
            }

            if (gpuLoad is not null) d["gpuPct"] = Math.Round(gpuLoad.Value, 1);
            if (gpuTemp is > 0) d["gpuTempC"] = Math.Round(gpuTemp.Value, 1);
            if (cpuTemp is > 0) d["cpuTempC"] = Math.Round(cpuTemp.Value, 1);
            if (fan is > 0) d["fanRpm"] = (int)fan.Value;
        }
        catch { /* sensor read failed; omit */ }
    }

    public void Dispose()
    {
        try { _computer?.Close(); } catch { /* ignore */ }
    }

    private sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);
        public void VisitHardware(IHardware hardware)
        {
            hardware.Update();
            foreach (var sub in hardware.SubHardware) sub.Accept(this);
        }
        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }
}
