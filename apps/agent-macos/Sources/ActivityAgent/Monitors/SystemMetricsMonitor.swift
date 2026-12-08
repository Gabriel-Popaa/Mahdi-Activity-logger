import Foundation
import Darwin
import IOKit.ps

/// Samples hardware/system stats periodically and emits `system_metrics` events:
/// CPU %, memory %, per-disk usage, network throughput, thermal pressure, battery.
/// GPU % and exact temperatures are not available through public macOS APIs (they are reported on Windows);
/// macOS reports the OS thermal-pressure level instead.
final class SystemMetricsMonitor {
    private let rec: Recorder
    private var timer: Timer?
    private var prevCpuTicks: (busy: Double, total: Double)?
    private var prevNet: (rx: UInt64, tx: UInt64, time: Date)?

    init(recorder: Recorder) { rec = recorder }

    func start() {
        // One quick priming read so the first real sample has deltas.
        _ = cpuUsage(); _ = netThroughput()
        timer = Timer.scheduledTimer(withTimeInterval: Config.metricsInterval, repeats: true) { [weak self] _ in
            self?.sample()
        }
    }

    func stop() { timer?.invalidate() }

    private func sample() {
        var d: [String: Any] = [:]
        if let cpu = cpuUsage() { d["cpuPct"] = round1(cpu) }
        let mem = memory()
        d["memUsedPct"] = round1(mem.pct)
        d["memUsedMb"] = Int(mem.used); d["memTotalMb"] = Int(mem.total)
        d["disks"] = disks()
        let net = netThroughput()
        d["netRxKbps"] = round1(net.rx); d["netTxKbps"] = round1(net.tx)
        d["thermal"] = thermalState()
        if let b = battery() {
            d["batteryPct"] = b.pct
            d["charging"] = b.charging
        }
        rec.emit(AgentEvent(type: "system_metrics", detail: d))
    }

    // MARK: CPU

    private func cpuUsage() -> Double? {
        var count = mach_msg_type_number_t(0)
        var info: processor_info_array_t?
        var cpuCount = natural_t(0)
        guard host_processor_info(mach_host_self(), PROCESSOR_CPU_LOAD_INFO, &cpuCount, &info, &count) == KERN_SUCCESS,
              let info else { return nil }
        defer { vm_deallocate(mach_task_self_, vm_address_t(bitPattern: info), vm_size_t(count) * vm_size_t(MemoryLayout<integer_t>.stride)) }

        var busy = 0.0, total = 0.0
        for cpu in 0..<Int(cpuCount) {
            let base = cpu * Int(CPU_STATE_MAX)
            let user = Double(info[base + Int(CPU_STATE_USER)])
            let system = Double(info[base + Int(CPU_STATE_SYSTEM)])
            let nice = Double(info[base + Int(CPU_STATE_NICE)])
            let idle = Double(info[base + Int(CPU_STATE_IDLE)])
            busy += user + system + nice
            total += user + system + nice + idle
        }
        defer { prevCpuTicks = (busy, total) }
        guard let prev = prevCpuTicks else { return nil }
        let dBusy = busy - prev.busy, dTotal = total - prev.total
        return dTotal > 0 ? max(0, min(100, dBusy / dTotal * 100)) : nil
    }

    // MARK: Memory

    private func memory() -> (used: Double, total: Double, pct: Double) {
        let total = Double(ProcessInfo.processInfo.physicalMemory) / 1_048_576
        var stats = vm_statistics64()
        var count = mach_msg_type_number_t(MemoryLayout<vm_statistics64>.stride / MemoryLayout<integer_t>.stride)
        let kr = withUnsafeMutablePointer(to: &stats) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                host_statistics64(mach_host_self(), HOST_VM_INFO64, $0, &count)
            }
        }
        guard kr == KERN_SUCCESS else { return (0, total, 0) }
        let page = Double(vm_kernel_page_size)
        let used = (Double(stats.active_count) + Double(stats.wire_count) + Double(stats.compressor_page_count)) * page / 1_048_576
        return (used, total, total > 0 ? used / total * 100 : 0)
    }

    // MARK: Disk

    private func disks() -> [[String: Any]] {
        var out: [[String: Any]] = []
        for path in ["/", FileManager.default.homeDirectoryForCurrentUser.path] {
            guard let v = try? URL(fileURLWithPath: path).resourceValues(forKeys: [.volumeTotalCapacityKey, .volumeAvailableCapacityKey]),
                  let total = v.volumeTotalCapacity, let avail = v.volumeAvailableCapacity, total > 0 else { continue }
            let usedPct = Double(total - avail) / Double(total) * 100
            let entry: [String: Any] = ["mount": path, "usedPct": round1(usedPct),
                                        "freeGb": round1(Double(avail) / 1_073_741_824),
                                        "totalGb": round1(Double(total) / 1_073_741_824)]
            if !out.contains(where: { ($0["totalGb"] as? Double) == (entry["totalGb"] as? Double) }) { out.append(entry) }
        }
        return out
    }

    // MARK: Network throughput

    private func netThroughput() -> (rx: Double, tx: Double) {
        var rx: UInt64 = 0, tx: UInt64 = 0
        var ifaddr: UnsafeMutablePointer<ifaddrs>?
        if getifaddrs(&ifaddr) == 0, let first = ifaddr {
            var ptr: UnsafeMutablePointer<ifaddrs>? = first
            while let p = ptr {
                let name = String(cString: p.pointee.ifa_name)
                if p.pointee.ifa_addr?.pointee.sa_family == UInt8(AF_LINK), !name.hasPrefix("lo") {
                    if let data = p.pointee.ifa_data?.assumingMemoryBound(to: if_data.self) {
                        rx += UInt64(data.pointee.ifi_ibytes)
                        tx += UInt64(data.pointee.ifi_obytes)
                    }
                }
                ptr = p.pointee.ifa_next
            }
            freeifaddrs(ifaddr)
        }
        let now = Date()
        defer { prevNet = (rx, tx, now) }
        guard let prev = prevNet else { return (0, 0) }
        let dt = now.timeIntervalSince(prev.time)
        guard dt > 0 else { return (0, 0) }
        let rxKbps = Double(rx &- prev.rx) / 1024 / dt
        let txKbps = Double(tx &- prev.tx) / 1024 / dt
        return (max(0, rxKbps), max(0, txKbps))
    }

    // MARK: Thermal & battery

    private func thermalState() -> String {
        switch ProcessInfo.processInfo.thermalState {
        case .nominal: return "nominal"
        case .fair: return "fair"
        case .serious: return "serious"
        case .critical: return "critical"
        @unknown default: return "unknown"
        }
    }

    private func battery() -> (pct: Int, charging: Bool)? {
        guard let blob = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let list = IOPSCopyPowerSourcesList(blob)?.takeRetainedValue() as? [CFTypeRef] else { return nil }
        for ps in list {
            guard let desc = IOPSGetPowerSourceDescription(blob, ps)?.takeUnretainedValue() as? [String: Any],
                  let cur = desc[kIOPSCurrentCapacityKey] as? Int,
                  let max = desc[kIOPSMaxCapacityKey] as? Int, max > 0 else { continue }
            let state = desc[kIOPSPowerSourceStateKey] as? String
            return (Int(round(Double(cur) / Double(max) * 100)), state == kIOPSACPowerValue)
        }
        return nil
    }

    private func round1(_ v: Double) -> Double { (v * 10).rounded() / 10 }
}
