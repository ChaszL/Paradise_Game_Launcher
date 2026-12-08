using LibreHardwareMonitor.Hardware;
using System;
using System.IO;

namespace ParadiseGameLauncher;

public class HardwareInfo
{
    // Creating int attributes for raw percentages starting at 0
    public int CPUValue { get; set; } = 0;
    public int GPUValue { get; set; } = 0;
    public int RAMValue { get; set; } = 0;
    public int DiskValue { get; set; } = 0;

    // Creating string attributes for displaying values with % sign
    public string CPUUsage => $"{CPUValue}%";
    public string GPUUsage => $"{GPUValue}%";
    public string RAMUsage => $"{RAMValue}%";
    public string DiskUsage => $"{DiskValue}%";

    // Storage across all internal drives combined.
    public long DiskTotalBytes { get; set; } = 0;
    public long DiskFreeBytes { get; set; } = 0;

    // e.g. "1.2 TB free of 3.0 TB"
    public string DiskSpace => $"{FormatSize(DiskFreeBytes)} free of {FormatSize(DiskTotalBytes)}";

    // Shows sizes the same way File Explorer does (1 TB = 1024 GB).
    private static string FormatSize(long bytes)
    {
        const double GB = 1024.0 * 1024 * 1024;
        const double TB = GB * 1024;
        return bytes >= TB ? $"{bytes / TB:0.0} TB" : $"{bytes / GB:0} GB";
    }

    // Dynamic colors based on capacity
    public string CPUColor => GetColor(CPUValue);
    public string GPUColor => GetColor(GPUValue);
    public string RAMColor => GetColor(RAMValue);
    public string DiskColor => GetColor(DiskValue);
    // Returns a color based on the value (0-100)
    private string GetColor(int value)
    {
        if (value >= 80) return "#FF4444"; // Red
        if (value >= 50) return "#FFD700"; // Yellow/Gold
        return "#00FF7F"; // Spring Green
    }
}

// Monitors CPU, GPU, and RAM usage using LibreHardwareMonitor.
public class HardwareMonitorService : IDisposable
{
    private Computer? _computer;
    private bool _available;

    public HardwareMonitorService()
    {
        try
        {
            // Initialize the Computer object to monitor CPU, GPU and RAM.
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
            };
            _computer.Open();
            _available = true;
        }
        catch
        {
            // Sensor access failed (no admin rights, unsupported hardware, VM, etc.)
            // Leave _available false so GetMetrics() returns safe zeroed data instead of crashing.
            _computer = null;
            _available = false;
        }
    }

    public HardwareInfo GetMetrics()
    {
        var info = new HardwareInfo();
        if (!_available || _computer == null) return info; // all zeros, UI just shows 0%

        float memUsed = 0;
        float memAvailable = 0;

        try
        {
            foreach (IHardware hardware in _computer.Hardware)
            {
                hardware.Update();

                foreach (ISensor sensor in hardware.Sensors)
                {
                    if (hardware.HardwareType == HardwareType.Cpu &&
                        sensor.SensorType == SensorType.Load &&
                        sensor.Name == "CPU Total")
                    {
                        info.CPUValue = (int)(sensor.Value ?? 0);
                    }

                    if ((hardware.HardwareType == HardwareType.GpuAmd || hardware.HardwareType == HardwareType.GpuNvidia) &&
                        sensor.SensorType == SensorType.Load)
                    {
                        if (sensor.Name == "GPU Core")
                        {
                            info.GPUValue = (int)(sensor.Value ?? 0);
                        }
                    }

                    if (hardware.HardwareType == HardwareType.Memory)
                    {
                        if (sensor.Name == "Memory Used") memUsed = sensor.Value ?? 0;
                        if (sensor.Name == "Memory Available") memAvailable = sensor.Value ?? 0;
                    }
                }
            }

            float totalRam = memUsed + memAvailable;
            if (totalRam > 0)
            {
                info.RAMValue = (int)((memUsed / totalRam) * 100);
            }
        }
        catch
        {
            // A sensor read failed mid-poll (e.g. device disconnected). Return whatever we got.
        }

        FillDiskSpace(info);
        return info;
    }

    // Adds up every internal drive into one total.
    // Uses .NET's DriveInfo instead of LibreHardwareMonitor.
    private static void FillDiskSpace(HardwareInfo info)
    {
        long total = 0;
        long free = 0;

        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            try
            {
                // Only internal drives: skips USB sticks, card readers, DVD drives and network drives.
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                    continue;

                total += drive.TotalSize;
                free += drive.TotalFreeSpace;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Drive disappeared or can't be read; leave it out of the total.
            }
        }

        info.DiskTotalBytes = total;
        info.DiskFreeBytes = free;
        info.DiskValue = total > 0 ? (int)((total - free) * 100 / total) : 0;
    }

    public void Dispose()
    {
        try { _computer?.Close(); } catch { }
        _computer = null;
    }
}