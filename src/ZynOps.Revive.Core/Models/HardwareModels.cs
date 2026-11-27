using ZynOps.Revive.Core.Enums;

namespace ZynOps.Revive.Core.Models;

public sealed record CpuInfo(
    string Name,
    string Manufacturer,
    int PhysicalCores,
    int LogicalProcessors,
    uint MaxClockSpeedMhz,
    string Architecture,
    double CurrentLoadPercent);

public sealed record MemoryInfo(
    ulong TotalBytes,
    ulong AvailableBytes,
    ulong UsedBytes,
    double UsedPercent,
    IReadOnlyList<MemoryModuleInfo> Modules);

public sealed record MemoryModuleInfo(
    string Manufacturer,
    ulong CapacityBytes,
    uint SpeedMhz,
    string FormFactor);

public sealed record GpuInfo(
    string Name,
    string DriverVersion,
    ulong DedicatedMemoryBytes,
    string VideoProcessor,
    string Status);

public sealed record StorageDriveInfo(
    string DeviceId,
    string Model,
    StorageMediaType MediaType,
    ulong TotalBytes,
    string InterfaceType,
    string HealthStatus,
    IReadOnlyList<VolumeInfo> Volumes);

public sealed record VolumeInfo(
    string DriveLetter,
    string Label,
    string FileSystem,
    ulong TotalBytes,
    ulong FreeBytes,
    ulong UsedBytes,
    double UsedPercent,
    bool IsSystemDrive);

public sealed record MotherboardInfo(
    string Manufacturer,
    string Product,
    string BiosVersion);

public sealed record WindowsOsInfo(
    string EditionName,
    string Version,
    string DisplayVersion,
    int BuildNumber,
    int Ubr,
    string Architecture,
    DateTimeOffset LastBootTime,
    bool IsWindows11,
    bool IsEndOfStandardSupport,
    string SupportStatusNote);

public sealed record HardwareProfile(
    DateTimeOffset CapturedAt,
    string MachineName,
    CpuInfo Cpu,
    MemoryInfo Memory,
    IReadOnlyList<GpuInfo> Gpus,
    IReadOnlyList<StorageDriveInfo> StorageDrives,
    MotherboardInfo Motherboard,
    WindowsOsInfo WindowsOs,
    HardwareTier Tier,
    string TierReason);

public sealed record LiveSystemMetrics(
    DateTimeOffset Timestamp,
    double CpuUsagePercent,
    ulong MemoryUsedBytes,
    ulong MemoryTotalBytes,
    double MemoryUsedPercent,
    double? GpuUsagePercent,
    double SystemDriveUsedPercent,
    ulong SystemDriveFreeBytes,
    int RunningProcessCount,
    TimeSpan Uptime);

public static class HardwareTierClassifier
{
    public static (HardwareTier Tier, string Reason) Classify(
        CpuInfo cpu,
        MemoryInfo memory,
        IReadOnlyList<GpuInfo> gpus,
        IReadOnlyList<StorageDriveInfo> drives)
    {
        double totalRamGb = memory.TotalBytes / (1024.0 * 1024.0 * 1024.0);
        bool hasSsdOrNvme = drives.Any(d => d.MediaType is StorageMediaType.Ssd or StorageMediaType.Nvme);
        bool hasDedicatedGpu = gpus.Any(g => g.DedicatedMemoryBytes >= 2UL * 1024 * 1024 * 1024);

        if (totalRamGb < 8.5 || cpu.LogicalProcessors <= 4 || !hasSsdOrNvme)
        {
            var reasons = new List<string>();
            if (totalRamGb < 8.5) reasons.Add($"{totalRamGb:F1} GB RAM");
            if (cpu.LogicalProcessors <= 4) reasons.Add($"{cpu.LogicalProcessors} logical threads");
            if (!hasSsdOrNvme) reasons.Add("no SSD/NVMe detected");
            return (HardwareTier.LowEnd, $"Low-End profile recommended ({string.Join(", ", reasons)}).");
        }

        if (totalRamGb >= 15.0 && cpu.LogicalProcessors >= 6 && hasDedicatedGpu && hasSsdOrNvme)
        {
            return (
                HardwareTier.HighPerformance,
                $"High-Performance profile ({totalRamGb:F1} GB RAM, {cpu.LogicalProcessors} threads, dedicated GPU, SSD/NVMe).");
        }

        return (
            HardwareTier.Balanced,
            $"Balanced profile ({totalRamGb:F1} GB RAM, {cpu.LogicalProcessors} threads).");
    }
}
