using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.HardwareDetection;

public sealed class WindowsHardwareDetector : IHardwareDetector
{
    private readonly ILogger<WindowsHardwareDetector> _logger;

    public WindowsHardwareDetector(ILogger<WindowsHardwareDetector> logger)
    {
        _logger = logger;
    }

    public Task<CpuInfo> DetectCpuAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        string name = "Unknown Processor";
        string manufacturer = "Unknown";
        int physicalCores = Environment.ProcessorCount;
        int logicalProcessors = Environment.ProcessorCount;
        uint maxClockMhz = 0;
        double loadPct = 0;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, LoadPercentage FROM Win32_Processor");
            foreach (ManagementObject obj in searcher.Get())
            {
                name = (obj["Name"]?.ToString() ?? name).Trim();
                manufacturer = (obj["Manufacturer"]?.ToString() ?? manufacturer).Trim();
                physicalCores = Convert.ToInt32(obj["NumberOfCores"] ?? physicalCores);
                logicalProcessors = Convert.ToInt32(obj["NumberOfLogicalProcessors"] ?? logicalProcessors);
                maxClockMhz = Convert.ToUInt32(obj["MaxClockSpeed"] ?? 0);
                if (obj["LoadPercentage"] is not null)
                    loadPct = Convert.ToDouble(obj["LoadPercentage"]);
                break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WMI Win32_Processor query failed; falling back to Environment");
        }

        return new CpuInfo(
            name,
            manufacturer,
            physicalCores,
            logicalProcessors,
            maxClockMhz,
            RuntimeInformation.OSArchitecture.ToString(),
            loadPct);
    }, ct);

    public Task<MemoryInfo> DetectMemoryAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        var memStatus = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        ulong totalBytes = 0;
        ulong availBytes = 0;

        if (GlobalMemoryStatusEx(ref memStatus))
        {
            totalBytes = memStatus.ullTotalPhys;
            availBytes = memStatus.ullAvailPhys;
        }

        var modules = new List<MemoryModuleInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Manufacturer, Capacity, Speed, FormFactor FROM Win32_PhysicalMemory");
            foreach (ManagementObject obj in searcher.Get())
            {
                ulong cap = Convert.ToUInt64(obj["Capacity"] ?? 0UL);
                uint speed = Convert.ToUInt32(obj["Speed"] ?? 0U);
                int ff = Convert.ToInt32(obj["FormFactor"] ?? 0);
                string mfg = (obj["Manufacturer"]?.ToString() ?? "Unknown").Trim();
                modules.Add(new MemoryModuleInfo(mfg, cap, speed, ff == 12 ? "SO-DIMM" : ff == 8 ? "DIMM" : "RAM"));
                if (totalBytes == 0) totalBytes += cap;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "WMI Win32_PhysicalMemory query failed");
        }

        ulong usedBytes = totalBytes >= availBytes ? totalBytes - availBytes : 0;
        double usedPct = totalBytes > 0 ? Math.Round(usedBytes * 100.0 / totalBytes, 1) : 0;

        return new MemoryInfo(totalBytes, availBytes, usedBytes, usedPct, modules);
    }, ct);

    public Task<IReadOnlyList<GpuInfo>> DetectGpusAsync(CancellationToken ct = default) => Task.Run<IReadOnlyList<GpuInfo>>(() =>
    {
        ct.ThrowIfCancellationRequested();
        var gpus = new List<GpuInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DriverVersion, AdapterRAM, VideoProcessor, Status FROM Win32_VideoController");
            foreach (ManagementObject obj in searcher.Get())
            {
                string name = (obj["Name"]?.ToString() ?? "Unknown GPU").Trim();
                string driver = (obj["DriverVersion"]?.ToString() ?? "Unknown").Trim();
                ulong vram = Convert.ToUInt64(obj["AdapterRAM"] ?? 0UL);
                string processor = (obj["VideoProcessor"]?.ToString() ?? name).Trim();
                string status = (obj["Status"]?.ToString() ?? "OK").Trim();

                // Win32_VideoController AdapterRAM is a 32-bit uint capped at 4GB; check registry qwMemorySize if >= 4GB
                vram = TryGetAccurateVramBytes(name, vram);

                gpus.Add(new GpuInfo(name, driver, vram, processor, status));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WMI Win32_VideoController query failed");
        }

        return gpus;
    }, ct);

    private static ulong TryGetAccurateVramBytes(string gpuName, ulong wmiFallback)
    {
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classKey is null) return wmiFallback;

            foreach (var subName in classKey.GetSubKeyNames())
            {
                if (!int.TryParse(subName, out _)) continue;
                using var sub = classKey.OpenSubKey(subName);
                var desc = sub?.GetValue("DriverDesc")?.ToString();
                if (desc is null || !desc.Equals(gpuName, StringComparison.OrdinalIgnoreCase)) continue;

                var qwMem = sub?.GetValue("HardwareInformation.qwMemorySize");
                if (qwMem is long l && l > 0) return (ulong)l;
                if (qwMem is byte[] bytes && bytes.Length >= 8)
                {
                    ulong val = BitConverter.ToUInt64(bytes, 0);
                    if (val > 0) return val;
                }
            }
        }
        catch
        {
            // Ignore registry read issues
        }
        return wmiFallback;
    }

    public Task<IReadOnlyList<StorageDriveInfo>> DetectStorageAsync(CancellationToken ct = default) => Task.Run<IReadOnlyList<StorageDriveInfo>>(() =>
    {
        ct.ThrowIfCancellationRequested();
        var drives = new List<StorageDriveInfo>();
        var mediaTypesByModel = QueryPhysicalDiskMediaTypes();
        var sysDriveRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        try
        {
            using var diskSearcher = new ManagementObjectSearcher(
                "SELECT DeviceID, Model, MediaType, Size, InterfaceType, Status, Index FROM Win32_DiskDrive");
            foreach (ManagementObject disk in diskSearcher.Get())
            {
                string deviceId = disk["DeviceID"]?.ToString() ?? string.Empty;
                string model = (disk["Model"]?.ToString() ?? "Unknown Drive").Trim();
                string rawMedia = disk["MediaType"]?.ToString() ?? string.Empty;
                string iface = (disk["InterfaceType"]?.ToString() ?? "Unknown").Trim();
                ulong size = Convert.ToUInt64(disk["Size"] ?? 0UL);
                string status = (disk["Status"]?.ToString() ?? "OK").Trim();

                var mediaType = ClassifyMediaType(model, rawMedia, iface, mediaTypesByModel);
                var volumes = GetVolumesForDisk(deviceId, sysDriveRoot);

                drives.Add(new StorageDriveInfo(deviceId, model, mediaType, size, iface, status, volumes));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WMI Win32_DiskDrive query failed; falling back to DriveInfo");
            var fallbackVolumes = DriveInfo.GetDrives()
                .Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
                .Select(d => new VolumeInfo(
                    d.Name.TrimEnd('\\'),
                    d.VolumeLabel,
                    d.DriveFormat,
                    (ulong)d.TotalSize,
                    (ulong)d.AvailableFreeSpace,
                    (ulong)(d.TotalSize - d.AvailableFreeSpace),
                    d.TotalSize > 0 ? Math.Round((d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize, 1) : 0,
                    d.Name.Equals(sysDriveRoot, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            drives.Add(new StorageDriveInfo("PhysicalDrive0", "System Storage", StorageMediaType.Unknown,
                (ulong)fallbackVolumes.Sum(v => (long)v.TotalBytes), "Unknown", "OK", fallbackVolumes));
        }

        return drives;
    }, ct);

    private static Dictionary<string, StorageMediaType> QueryPhysicalDiskMediaTypes()
    {
        var map = new Dictionary<string, StorageMediaType>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"\\.\root\Microsoft\Windows\Storage",
                "SELECT FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk");
            foreach (ManagementObject obj in searcher.Get())
            {
                string name = (obj["FriendlyName"]?.ToString() ?? string.Empty).Trim();
                int mediaType = Convert.ToInt32(obj["MediaType"] ?? 0);
                int busType = Convert.ToInt32(obj["BusType"] ?? 0);

                var classified = busType == 17 ? StorageMediaType.Nvme
                    : mediaType == 4 ? StorageMediaType.Ssd
                    : mediaType == 3 ? StorageMediaType.Hdd
                    : StorageMediaType.Unknown;

                if (!string.IsNullOrEmpty(name) && classified != StorageMediaType.Unknown)
                    map[name] = classified;
            }
        }
        catch
        {
            // MSFT_PhysicalDisk may not be available on all configurations
        }
        return map;
    }

    private static StorageMediaType ClassifyMediaType(
        string model,
        string rawMedia,
        string iface,
        Dictionary<string, StorageMediaType> msftMap)
    {
        if (rawMedia.Contains("Removable", StringComparison.OrdinalIgnoreCase) ||
            iface.Equals("USB", StringComparison.OrdinalIgnoreCase))
            return StorageMediaType.Removable;

        if (msftMap.TryGetValue(model, out var exact))
            return exact;

        foreach (var kvp in msftMap)
        {
            if (model.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase) ||
                kvp.Key.Contains(model, StringComparison.OrdinalIgnoreCase))
                return kvp.Value;
        }

        if (model.Contains("NVMe", StringComparison.OrdinalIgnoreCase)) return StorageMediaType.Nvme;
        if (model.Contains("SSD", StringComparison.OrdinalIgnoreCase)) return StorageMediaType.Ssd;
        return StorageMediaType.Hdd;
    }

    private static List<VolumeInfo> GetVolumesForDisk(string deviceId, string sysDriveRoot)
    {
        var volumes = new List<VolumeInfo>();
        try
        {
            var escaped = deviceId.Replace("\\", "\\\\");
            using var partSearcher = new ManagementObjectSearcher(
                $"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='{escaped}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
            foreach (ManagementObject part in partSearcher.Get())
            {
                var partId = part["DeviceID"]?.ToString();
                if (string.IsNullOrEmpty(partId)) continue;

                using var logicalSearcher = new ManagementObjectSearcher(
                    $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{partId}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");
                foreach (ManagementObject logical in logicalSearcher.Get())
                {
                    string letter = logical["DeviceID"]?.ToString() ?? string.Empty;
                    string label = logical["VolumeName"]?.ToString() ?? string.Empty;
                    string fs = logical["FileSystem"]?.ToString() ?? "NTFS";
                    ulong total = Convert.ToUInt64(logical["Size"] ?? 0UL);
                    ulong free = Convert.ToUInt64(logical["FreeSpace"] ?? 0UL);
                    ulong used = total >= free ? total - free : 0;
                    double usedPct = total > 0 ? Math.Round(used * 100.0 / total, 1) : 0;
                    bool isSys = sysDriveRoot.StartsWith(letter, StringComparison.OrdinalIgnoreCase);

                    volumes.Add(new VolumeInfo(letter, label, fs, total, free, used, usedPct, isSys));
                }
            }
        }
        catch
        {
            // Ignore association lookup errors
        }
        return volumes;
    }

    public Task<MotherboardInfo> DetectMotherboardAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        string mfg = "Unknown", product = "Unknown", bios = "Unknown";
        try
        {
            using var board = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            foreach (ManagementObject obj in board.Get())
            {
                mfg = (obj["Manufacturer"]?.ToString() ?? mfg).Trim();
                product = (obj["Product"]?.ToString() ?? product).Trim();
                break;
            }
            using var biosSearcher = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS");
            foreach (ManagementObject obj in biosSearcher.Get())
            {
                bios = (obj["SMBIOSBIOSVersion"]?.ToString() ?? bios).Trim();
                break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Motherboard/BIOS detection failed");
        }
        return new MotherboardInfo(mfg, product, bios);
    }, ct);

    public Task<WindowsOsInfo> DetectWindowsInfoAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        string edition = "Windows";
        string displayVersion = string.Empty;
        int build = Environment.OSVersion.Version.Build;
        int ubr = 0;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is not null)
            {
                edition = key.GetValue("ProductName")?.ToString() ?? edition;
                displayVersion = key.GetValue("DisplayVersion")?.ToString()
                    ?? key.GetValue("ReleaseId")?.ToString() ?? string.Empty;
                if (int.TryParse(key.GetValue("CurrentBuildNumber")?.ToString(), out var b))
                    build = b;
                if (key.GetValue("UBR") is int u)
                    ubr = u;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Registry Windows version lookup failed");
        }

        bool isWin11 = build >= 22000;
        if (isWin11 && edition.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
        {
            // Windows 11 still reports "Windows 10" in ProductName in registry; normalize display
            edition = edition.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
        }

        bool isWin10Eos = !isWin11;
        string supportNote = isWin11
            ? "Windows 11 — Actively supported."
            : "Windows 10 reached end of standard support (Oct 2025). Review ESU or Windows 11 upgrade options.";

        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var lastBoot = DateTimeOffset.Now - uptime;

        return new WindowsOsInfo(
            edition,
            Environment.OSVersion.Version.ToString(),
            displayVersion,
            build,
            ubr,
            RuntimeInformation.OSArchitecture.ToString(),
            lastBoot,
            isWin11,
            isWin10Eos,
            supportNote);
    }, ct);

    public async Task<HardwareProfile> GetFullHardwareProfileAsync(CancellationToken ct = default)
    {
        var cpuTask = DetectCpuAsync(ct);
        var memTask = DetectMemoryAsync(ct);
        var gpuTask = DetectGpusAsync(ct);
        var diskTask = DetectStorageAsync(ct);
        var boardTask = DetectMotherboardAsync(ct);
        var osTask = DetectWindowsInfoAsync(ct);

        await Task.WhenAll(cpuTask, memTask, gpuTask, diskTask, boardTask, osTask);

        var cpu = await cpuTask;
        var mem = await memTask;
        var gpus = await gpuTask;
        var drives = await diskTask;
        var board = await boardTask;
        var os = await osTask;

        var (tier, reason) = HardwareTierClassifier.Classify(cpu, mem, gpus, drives);

        return new HardwareProfile(
            DateTimeOffset.UtcNow,
            Environment.MachineName,
            cpu,
            mem,
            gpus,
            drives,
            board,
            os,
            tier,
            reason);
    }

    public Task<LiveSystemMetrics> GetLiveMetricsAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        double cpuLoad = 0;
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'");
            foreach (ManagementObject obj in searcher.Get())
            {
                cpuLoad = Convert.ToDouble(obj["PercentProcessorTime"] ?? 0);
                break;
            }
        }
        catch
        {
            // Ignore transient perf counter error
        }

        var memStatus = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        ulong totalMem = 0, availMem = 0;
        if (GlobalMemoryStatusEx(ref memStatus))
        {
            totalMem = memStatus.ullTotalPhys;
            availMem = memStatus.ullAvailPhys;
        }
        ulong usedMem = totalMem >= availMem ? totalMem - availMem : 0;
        double memPct = totalMem > 0 ? Math.Round(usedMem * 100.0 / totalMem, 1) : 0;

        var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        var sysDrive = new DriveInfo(sysRoot);
        ulong sysFree = sysDrive.IsReady ? (ulong)sysDrive.AvailableFreeSpace : 0;
        ulong sysTotal = sysDrive.IsReady ? (ulong)sysDrive.TotalSize : 0;
        double sysUsedPct = sysTotal > 0 ? Math.Round((sysTotal - sysFree) * 100.0 / sysTotal, 1) : 0;

        int procCount = Process.GetProcesses().Length;
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

        return new LiveSystemMetrics(
            DateTimeOffset.UtcNow,
            Math.Clamp(cpuLoad, 0, 100),
            usedMem,
            totalMem,
            memPct,
            null,
            sysUsedPct,
            sysFree,
            procCount,
            uptime);
    }, ct);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
