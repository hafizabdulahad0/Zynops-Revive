using System.Management;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.SystemScanner;

/// <summary>
/// Performs real Windows system scans across hardware, storage, memory, startup, junk, security, and OS health.
/// </summary>
public sealed class WindowsSystemScanner : ISystemScanner
{
    private const long JunkMediumThresholdBytes = 1024L * 1024L * 1024L; // 1 GB
    private const long JunkLowThresholdBytes = 250L * 1024L * 1024L;    // 250 MB

    private readonly IHardwareDetector _hardwareDetector;
    private readonly IQuickSystemOverviewProvider _overviewProvider;
    private readonly IDatabaseService _databaseService;
    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsSystemScanner> _logger;

    public event EventHandler<ScanProgressEventArgs>? ProgressChanged;

    public WindowsSystemScanner(
        IHardwareDetector hardwareDetector,
        IQuickSystemOverviewProvider overviewProvider,
        IDatabaseService databaseService,
        IAuditLogger auditLogger,
        ILogger<WindowsSystemScanner> logger)
    {
        _hardwareDetector = hardwareDetector;
        _overviewProvider = overviewProvider;
        _databaseService = databaseService;
        _auditLogger = auditLogger;
        _logger = logger;
    }

    public async Task<ScanSummary> RunScanAsync(ScanType scanType, CancellationToken ct = default)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var issues = new List<ScanIssue>();

        _logger.LogInformation("Starting {ScanType} system scan.", scanType);
        ReportProgress(0, "Initializing Scan", $"Preparing {scanType} scan...");
        ct.ThrowIfCancellationRequested();

        switch (scanType)
        {
            case ScanType.Quick:
                await RunQuickScanAsync(issues, ct).ConfigureAwait(false);
                break;
            case ScanType.FullSystemAudit:
                await RunFullSystemAuditAsync(issues, ct).ConfigureAwait(false);
                break;
            case ScanType.Startup:
                await RunStartupScanAsync(issues, ct).ConfigureAwait(false);
                break;
            case ScanType.Junk:
                await RunJunkScanAsync(issues, ct).ConfigureAwait(false);
                break;
            case ScanType.Security:
                await RunSecurityScanAsync(issues, ct).ConfigureAwait(false);
                break;
            case ScanType.WindowsHealth:
                await RunWindowsHealthScanAsync(issues, ct).ConfigureAwait(false);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scanType), scanType, "Unsupported scan type.");
        }

        ct.ThrowIfCancellationRequested();
        var completedAt = DateTimeOffset.UtcNow;

        var summary = new ScanSummary(
            Id: 0,
            ScanType: scanType,
            StartedAt: startedAt,
            CompletedAt: completedAt,
            Status: "Completed",
            Issues: issues.AsReadOnly());

        ReportProgress(95, "Saving Results", "Persisting scan summary and audit log...");
        await _databaseService.SaveScanSummaryAsync(summary, ct).ConfigureAwait(false);
        await _auditLogger.LogOperationAsync(
            "SystemScanner",
            $"RunScan:{scanType}",
            $"Completed {scanType} scan with {issues.Count} issue(s).",
            "Success",
            ct).ConfigureAwait(false);

        ReportProgress(100, "Scan Complete", $"Completed {scanType} scan ({issues.Count} issue(s) found).");
        _logger.LogInformation("Completed {ScanType} system scan with {IssueCount} issue(s).", scanType, issues.Count);

        return summary;
    }

    private async Task RunQuickScanAsync(List<ScanIssue> issues, CancellationToken ct)
    {
        var (hardware, metrics) = await CollectHardwareAndMetricsAsync(15, 35, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(55, "Health Assessment", "Evaluating overall system health, startup, security, and OS status...");
        var assessment = await _overviewProvider.AssessCurrentHealthAsync(hardware, metrics, ct).ConfigureAwait(false);
        AddUniqueIssues(issues, assessment.DetectedIssues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(80, "Temp & Junk Check", "Measuring temporary file folders...");
        await Task.Run(() => InspectTempFolders(issues, ct), ct).ConfigureAwait(false);
    }

    private async Task RunFullSystemAuditAsync(List<ScanIssue> issues, CancellationToken ct)
    {
        var (hardware, metrics) = await CollectHardwareAndMetricsAsync(10, 25, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(40, "Health Assessment", "Running baseline system health assessment...");
        var assessment = await _overviewProvider.AssessCurrentHealthAsync(hardware, metrics, ct).ConfigureAwait(false);
        AddUniqueIssues(issues, assessment.DetectedIssues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(55, "Storage & Disk Audit", "Inspecting drive health and volume capacity...");
        InspectStorageAndDiskUsage(hardware, metrics, issues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(65, "Memory Pressure Check", "Analyzing RAM utilization...");
        InspectMemoryPressure(metrics, issues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(75, "Startup Inspection", "Counting Registry and Startup folder entries...");
        await Task.Run(() => InspectStartupEntries(issues, ct), ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(82, "Temp & Junk Audit", "Measuring temporary file folders...");
        await Task.Run(() => InspectTempFolders(issues, ct), ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(88, "Security & OS Audit", "Verifying Microsoft Defender and Windows support status...");
        await Task.Run(() =>
        {
            InspectDefenderStatus(issues);
            InspectWindowsOsHealth(hardware.WindowsOs, metrics, issues);
        }, ct).ConfigureAwait(false);
    }

    private async Task RunStartupScanAsync(List<ScanIssue> issues, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ReportProgress(35, "Startup Inspection", "Scanning Registry Run/RunOnce keys and Startup folders...");
        int count = await Task.Run(() => InspectStartupEntries(issues, ct), ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(75, "Startup Analysis", $"Evaluated {count} startup entry/entries.");
    }

    private async Task RunJunkScanAsync(List<ScanIssue> issues, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ReportProgress(25, "Live Disk Metrics", "Checking system drive utilization...");
        var metrics = await _hardwareDetector.GetLiveMetricsAsync(ct).ConfigureAwait(false);
        InspectSystemDriveUsage(metrics, issues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(60, "Temp Folders", "Measuring user and Windows temporary directories...");
        var totalTempBytes = await Task.Run(() => InspectTempFolders(issues, ct), ct).ConfigureAwait(false);

        ReportProgress(85, "Junk Summary", $"Measured {FormatHelper.FormatBytes((ulong)Math.Max(0, totalTempBytes))} in temporary folders.");
    }

    private async Task RunSecurityScanAsync(List<ScanIssue> issues, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ReportProgress(30, "OS Support Check", "Checking Windows edition and support lifecycle...");
        var windowsInfo = await _hardwareDetector.DetectWindowsInfoAsync(ct).ConfigureAwait(false);
        InspectWindowsSupportStatus(windowsInfo, issues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(65, "Defender Status", "Querying Microsoft Defender antivirus and real-time protection...");
        await Task.Run(() => InspectDefenderStatus(issues), ct).ConfigureAwait(false);
    }

    private async Task RunWindowsHealthScanAsync(List<ScanIssue> issues, CancellationToken ct)
    {
        var (hardware, metrics) = await CollectHardwareAndMetricsAsync(20, 45, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(65, "Windows Health", "Checking Windows 10 EOS status, uptime, memory, and disk health...");
        InspectWindowsOsHealth(hardware.WindowsOs, metrics, issues);
        InspectMemoryPressure(metrics, issues);
        InspectStorageAndDiskUsage(hardware, metrics, issues);

        ct.ThrowIfCancellationRequested();
        ReportProgress(82, "Overview Cross-Check", "Correlating with system health overview...");
        var assessment = await _overviewProvider.AssessCurrentHealthAsync(hardware, metrics, ct).ConfigureAwait(false);
        AddUniqueIssues(issues, assessment.DetectedIssues);
    }

    private async Task<(HardwareProfile Hardware, LiveSystemMetrics Metrics)> CollectHardwareAndMetricsAsync(
        int hardwarePercent,
        int metricsPercent,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ReportProgress(hardwarePercent, "Hardware Detection", "Collecting CPU, RAM, storage, GPU, and OS profile...");
        var hardware = await _hardwareDetector.GetFullHardwareProfileAsync(ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();
        ReportProgress(metricsPercent, "Live Metrics", "Sampling live CPU, memory, and disk utilization...");
        var metrics = await _hardwareDetector.GetLiveMetricsAsync(ct).ConfigureAwait(false);

        return (hardware, metrics);
    }

    private long InspectTempFolders(List<ScanIssue> issues, CancellationToken ct)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userTemp = Path.GetTempPath();
        if (!string.IsNullOrWhiteSpace(userTemp))
            paths.Add(Path.GetFullPath(userTemp.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

        const string windowsTemp = @"C:\Windows\Temp";
        if (Directory.Exists(windowsTemp))
            paths.Add(Path.GetFullPath(windowsTemp));

        long totalBytes = 0;
        long totalFiles = 0;

        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            var (bytes, files) = MeasureDirectorySizeSafe(path, ct);
            totalBytes += bytes;
            totalFiles += files;
        }

        if (totalBytes >= JunkMediumThresholdBytes)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Junk",
                "Large temporary file accumulation detected",
                $"{FormatHelper.FormatBytes((ulong)totalBytes)} across {totalFiles:N0} temporary file(s) in user and Windows temp folders.",
                IssueSeverity.Medium,
                "Run Smart Junk Cleaner to safely remove stale temporary files."));
        }
        else if (totalBytes >= JunkLowThresholdBytes)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Junk",
                "Moderate temporary files detected",
                $"{FormatHelper.FormatBytes((ulong)totalBytes)} across {totalFiles:N0} temporary file(s) in temp folders.",
                IssueSeverity.Low,
                "Consider cleaning temporary files to reclaim disk space."));
        }

        return totalBytes;
    }

    private (long Bytes, long Files) MeasureDirectorySizeSafe(string rootPath, CancellationToken ct)
    {
        if (!Directory.Exists(rootPath))
            return (0, 0);

        long totalBytes = 0;
        long fileCount = 0;
        var pending = new Stack<string>();
        pending.Push(rootPath);

        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var currentDir = pending.Pop();

            try
            {
                foreach (var file in Directory.EnumerateFiles(currentDir))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Exists)
                        {
                            totalBytes += info.Length;
                            fileCount++;
                        }
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
                    {
                        // Skip inaccessible or locked files
                    }
                }

                foreach (var subDir in Directory.EnumerateDirectories(currentDir))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var attrs = File.GetAttributes(subDir);
                        if ((attrs & FileAttributes.ReparsePoint) == 0)
                            pending.Push(subDir);
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
                    {
                        // Skip inaccessible subdirectories
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException or DirectoryNotFoundException)
            {
                _logger.LogDebug(ex, "Skipping inaccessible directory during temp scan: {Directory}", currentDir);
            }
        }

        return (totalBytes, fileCount);
    }

    private static int InspectStartupEntries(List<ScanIssue> issues, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        int count = 0;

        string[] runPaths =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"
        ];

        foreach (var path in runPaths)
        {
            ct.ThrowIfCancellationRequested();
            count += CountRegistryValues(Registry.CurrentUser, path);
            count += CountRegistryValues(Registry.LocalMachine, path);
        }

        count += CountFolderFiles(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
        count += CountFolderFiles(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));

        if (count >= 12)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Startup",
                "Many startup entries detected",
                $"{count} startup entries found across Registry and Startup folders.",
                IssueSeverity.Low,
                "Review Startup Manager to disable non-essential auto-launch items."));
        }

        return count;
    }

    private static int CountRegistryValues(RegistryKey root, string subKeyPath)
    {
        try
        {
            using var key = root.OpenSubKey(subKeyPath);
            return key?.GetValueNames().Length ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    private static int CountFolderFiles(string folderPath)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath)
                ? Directory.GetFiles(folderPath).Length
                : 0;
        }
        catch
        {
            return 0;
        }
    }

    private void InspectDefenderStatus(List<ScanIssue> issues)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"\\.\root\Microsoft\Windows\Defender",
                "SELECT AntivirusEnabled, RealTimeProtectionEnabled FROM MSFT_MpComputerStatus");
            foreach (ManagementObject obj in searcher.Get())
            {
                bool av = Convert.ToBoolean(obj["AntivirusEnabled"] ?? false);
                bool rtp = Convert.ToBoolean(obj["RealTimeProtectionEnabled"] ?? false);
                if (av && rtp)
                    return;

                string status = av ? "Defender Enabled (Real-Time Paused)" : "Defender Disabled";
                AddUniqueIssue(issues, new ScanIssue(
                    "Security",
                    "Microsoft Defender real-time protection status needs attention",
                    status,
                    IssueSeverity.High,
                    "Open Security Center or Windows Security to verify active protection."));
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "MSFT_MpComputerStatus query unavailable");
        }
    }

    private static void InspectSystemDriveUsage(LiveSystemMetrics metrics, List<ScanIssue> issues)
    {
        if (metrics.SystemDriveUsedPercent >= 90)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Storage",
                "System drive is critically low on space",
                $"System drive is {metrics.SystemDriveUsedPercent:F1}% full ({FormatHelper.FormatBytes(metrics.SystemDriveFreeBytes)} free).",
                IssueSeverity.High,
                "Run Smart Junk Cleaner or free up disk space."));
        }
        else if (metrics.SystemDriveUsedPercent >= 80)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Storage",
                "System drive storage is getting high",
                $"System drive is {metrics.SystemDriveUsedPercent:F1}% full ({FormatHelper.FormatBytes(metrics.SystemDriveFreeBytes)} free).",
                IssueSeverity.Medium,
                "Review temporary files and large unused applications."));
        }
    }

    private static void InspectStorageAndDiskUsage(HardwareProfile hardware, LiveSystemMetrics metrics, List<ScanIssue> issues)
    {
        InspectSystemDriveUsage(metrics, issues);

        foreach (var drive in hardware.StorageDrives)
        {
            if (!string.IsNullOrWhiteSpace(drive.HealthStatus) &&
                !drive.HealthStatus.Equals("OK", StringComparison.OrdinalIgnoreCase) &&
                !drive.HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase) &&
                !drive.HealthStatus.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                AddUniqueIssue(issues, new ScanIssue(
                    "Storage",
                    $"Drive health warning on {drive.Model}",
                    $"Reported drive health status: {drive.HealthStatus}.",
                    IssueSeverity.High,
                    "Back up important data and run SMART diagnostics."));
            }
        }
    }

    private static void InspectMemoryPressure(LiveSystemMetrics metrics, List<ScanIssue> issues)
    {
        if (metrics.MemoryUsedPercent >= 90)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Memory",
                "Critical RAM utilization detected",
                $"Memory usage is currently {metrics.MemoryUsedPercent:F1}%.",
                IssueSeverity.High,
                "Close memory-intensive applications and reduce startup items."));
        }
        else if (metrics.MemoryUsedPercent >= 85)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Memory",
                "High RAM utilization detected",
                $"Memory usage is currently {metrics.MemoryUsedPercent:F1}%.",
                IssueSeverity.Medium,
                "Inspect active processes and reduce startup applications."));
        }
    }

    private static void InspectWindowsSupportStatus(WindowsOsInfo windowsOs, List<ScanIssue> issues)
    {
        if (windowsOs.IsEndOfStandardSupport)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Windows Update",
                "Windows 10 standard support ended",
                windowsOs.SupportStatusNote,
                IssueSeverity.Info,
                "Check Windows Update & Upgrade Assistant for ESU or Windows 11 eligibility."));
        }
    }

    private static void InspectWindowsOsHealth(WindowsOsInfo windowsOs, LiveSystemMetrics metrics, List<ScanIssue> issues)
    {
        InspectWindowsSupportStatus(windowsOs, issues);

        if (metrics.Uptime.TotalDays >= 14)
        {
            AddUniqueIssue(issues, new ScanIssue(
                "Windows Health",
                "Extended system uptime detected",
                $"System has been running for {FormatHelper.FormatUptime(metrics.Uptime)} without a full restart.",
                IssueSeverity.Info,
                "Restart Windows periodically to apply pending updates and clear kernel state."));
        }
    }

    private static void AddUniqueIssues(List<ScanIssue> target, IEnumerable<ScanIssue> source)
    {
        foreach (var issue in source)
            AddUniqueIssue(target, issue);
    }

    private static void AddUniqueIssue(List<ScanIssue> target, ScanIssue issue)
    {
        bool exists = target.Any(existing =>
            string.Equals(existing.Category, issue.Category, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.Title, issue.Title, StringComparison.OrdinalIgnoreCase));

        if (!exists)
            target.Add(issue);
    }

    private void ReportProgress(int percentComplete, string currentStep, string details)
    {
        ProgressChanged?.Invoke(this, new ScanProgressEventArgs(
            Math.Clamp(percentComplete, 0, 100),
            currentStep,
            details));
    }
}
