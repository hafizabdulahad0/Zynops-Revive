using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.App.ViewModels;

public sealed record StorageDriveDisplay(
    string Model,
    string MediaTypeLabel,
    string CapacityText,
    string InterfaceType,
    string VolumesSummary,
    double PrimaryUsedPercent);

public sealed record IssueDisplay(
    string Category,
    string Title,
    string Description,
    string Severity,
    string Recommendation);

public partial class DashboardViewModel : ObservableObject
{
    private readonly IHardwareDetector _hardwareDetector;
    private readonly IQuickSystemOverviewProvider _overviewProvider;
    private readonly IDatabaseService _db;
    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<DashboardViewModel> _logger;
    private readonly DispatcherTimer _liveTimer;

    private HardwareProfile? _cachedProfile;

    [ObservableProperty] private bool _isLoading = true;
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private string _statusBanner = "Inspecting system hardware...";

    // Health & Overview
    [ObservableProperty] private int _healthScore;
    [ObservableProperty] private string _healthStatusLabel = "Checking...";
    [ObservableProperty] private string _healthSummary = "Gathering real system telemetry...";
    [ObservableProperty] private string _lastScanText = "Not scanned yet";
    [ObservableProperty] private string _securityStatusText = "Checking...";
    [ObservableProperty] private int _startupAppsCount;
    [ObservableProperty] private int _installedAppsCount;
    [ObservableProperty] private int _runningProcessesCount;

    // Live Utilization
    [ObservableProperty] private double _cpuUsagePercent;
    [ObservableProperty] private string _cpuUsageText = "0%";
    [ObservableProperty] private double _ramUsagePercent;
    [ObservableProperty] private string _ramUsageText = "0 / 0 GB";
    [ObservableProperty] private double _systemDriveUsedPercent;
    [ObservableProperty] private string _systemDriveFreeText = "--";
    [ObservableProperty] private string _uptimeText = "--";

    // Hardware Specifications
    [ObservableProperty] private string _machineName = Environment.MachineName;
    [ObservableProperty] private string _cpuName = "Detecting...";
    [ObservableProperty] private string _cpuDetails = "--";
    [ObservableProperty] private string _ramSummary = "Detecting...";
    [ObservableProperty] private string _gpuName = "Detecting...";
    [ObservableProperty] private string _gpuDetails = "--";
    [ObservableProperty] private string _windowsVersionText = "Detecting...";
    [ObservableProperty] private string _windowsSupportNote = string.Empty;
    [ObservableProperty] private string _hardwareTierBadge = "Analyzing...";
    [ObservableProperty] private string _hardwareTierReason = string.Empty;
    [ObservableProperty] private string _motherboardText = "--";

    public ObservableCollection<StorageDriveDisplay> StorageDrives { get; } = [];
    public ObservableCollection<IssueDisplay> IdentifiedIssues { get; } = [];

    public DashboardViewModel(
        IHardwareDetector hardwareDetector,
        IQuickSystemOverviewProvider overviewProvider,
        IDatabaseService db,
        IAuditLogger auditLogger,
        ILogger<DashboardViewModel> logger)
    {
        _hardwareDetector = hardwareDetector;
        _overviewProvider = overviewProvider;
        _db = db;
        _auditLogger = auditLogger;
        _logger = logger;

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _liveTimer.Tick += async (_, _) => await RefreshLiveMetricsAsync();
    }

    public async Task InitializeAsync()
    {
        try
        {
            IsLoading = true;
            StatusBanner = "Detecting hardware and Windows configuration...";

            _cachedProfile = await _hardwareDetector.GetFullHardwareProfileAsync();
            ApplyHardwareProfile(_cachedProfile);

            var metrics = await _hardwareDetector.GetLiveMetricsAsync();
            ApplyLiveMetrics(metrics);

            var assessment = await _overviewProvider.AssessCurrentHealthAsync(_cachedProfile, metrics);
            ApplyHealthAssessment(assessment);

            var lastScan = await _db.GetLastScanTimestampAsync();
            LastScanText = lastScan.HasValue
                ? lastScan.Value.ToLocalTime().ToString("g")
                : "No saved scan yet";

            await _db.SaveHardwareSnapshotAsync(_cachedProfile);
            StatusBanner = $"Ready — {_cachedProfile.MachineName} ({_cachedProfile.Tier})";

            _liveTimer.Start();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Dashboard initialization failed");
            StatusBanner = $"Error inspecting system: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ScanMyPcAsync()
    {
        if (IsScanning) return;

        try
        {
            IsScanning = true;
            var startedAt = DateTimeOffset.UtcNow;
            StatusBanner = "Scanning hardware, storage, startup entries, and security status...";

            _cachedProfile = await _hardwareDetector.GetFullHardwareProfileAsync();
            ApplyHardwareProfile(_cachedProfile);

            var metrics = await _hardwareDetector.GetLiveMetricsAsync();
            ApplyLiveMetrics(metrics);

            var assessment = await _overviewProvider.AssessCurrentHealthAsync(_cachedProfile, metrics);
            ApplyHealthAssessment(assessment);

            var completedAt = DateTimeOffset.UtcNow;
            var summary = new ScanSummary(
                0,
                ScanType.Quick,
                startedAt,
                completedAt,
                "Completed",
                assessment.DetectedIssues);

            await _db.SaveScanSummaryAsync(summary);
            await _auditLogger.LogOperationAsync(
                "Dashboard",
                "QuickSystemScan",
                $"Score: {assessment.HealthScore}/100, Issues: {assessment.DetectedIssues.Count}",
                "Success");

            LastScanText = completedAt.ToLocalTime().ToString("g");
            StatusBanner = $"Scan complete — {assessment.StatusLabel} ({assessment.HealthScore}/100)";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Quick PC scan failed");
            StatusBanner = $"Scan failed: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async Task RefreshLiveMetricsAsync()
    {
        if (IsLoading || IsScanning) return;
        try
        {
            var metrics = await _hardwareDetector.GetLiveMetricsAsync();
            ApplyLiveMetrics(metrics);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Live metrics refresh skipped");
        }
    }

    private void ApplyHardwareProfile(HardwareProfile p)
    {
        MachineName = p.MachineName;
        CpuName = p.Cpu.Name;
        CpuDetails = $"{p.Cpu.PhysicalCores} Cores / {p.Cpu.LogicalProcessors} Threads • Max {FormatHelper.FormatFrequencyMhz(p.Cpu.MaxClockSpeedMhz)} • {p.Cpu.Architecture}";

        var moduleSummary = p.Memory.Modules.Count > 0
            ? $" ({p.Memory.Modules.Count} module{(p.Memory.Modules.Count > 1 ? "s" : "")} @ {p.Memory.Modules.Max(m => m.SpeedMhz)} MHz)"
            : string.Empty;
        RamSummary = $"{FormatHelper.FormatBytes(p.Memory.TotalBytes)} Total{moduleSummary}";

        var primaryGpu = p.Gpus.FirstOrDefault();
        if (primaryGpu is not null)
        {
            GpuName = primaryGpu.Name;
            GpuDetails = primaryGpu.DedicatedMemoryBytes > 0
                ? $"{FormatHelper.FormatBytes(primaryGpu.DedicatedMemoryBytes)} VRAM • Driver {primaryGpu.DriverVersion}"
                : $"Driver {primaryGpu.DriverVersion} • Status: {primaryGpu.Status}";
        }
        else
        {
            GpuName = "No GPU detected";
            GpuDetails = "--";
        }

        string ver = string.IsNullOrWhiteSpace(p.WindowsOs.DisplayVersion) ? string.Empty : $" {p.WindowsOs.DisplayVersion}";
        WindowsVersionText = $"{p.WindowsOs.EditionName}{ver} (Build {p.WindowsOs.BuildNumber}.{p.WindowsOs.Ubr})";
        WindowsSupportNote = p.WindowsOs.SupportStatusNote;
        MotherboardText = $"{p.Motherboard.Manufacturer} {p.Motherboard.Product} (BIOS {p.Motherboard.BiosVersion})";

        HardwareTierBadge = p.Tier switch
        {
            HardwareTier.HighPerformance => "High-Performance Tier",
            HardwareTier.Balanced => "Balanced Tier",
            _ => "Low-End Tier"
        };
        HardwareTierReason = p.TierReason;

        StorageDrives.Clear();
        foreach (var d in p.StorageDrives)
        {
            var volText = d.Volumes.Count > 0
                ? string.Join("  |  ", d.Volumes.Select(v =>
                    $"{v.DriveLetter} {FormatHelper.FormatBytes(v.FreeBytes)} free / {FormatHelper.FormatBytes(v.TotalBytes)} ({v.UsedPercent:F0}% used)"))
                : "No mounted volumes";
            double primaryPct = d.Volumes.FirstOrDefault()?.UsedPercent ?? 0;

            StorageDrives.Add(new StorageDriveDisplay(
                d.Model,
                d.MediaType.ToString().ToUpperInvariant(),
                FormatHelper.FormatBytes(d.TotalBytes),
                d.InterfaceType,
                volText,
                primaryPct));
        }
    }

    private void ApplyLiveMetrics(LiveSystemMetrics m)
    {
        CpuUsagePercent = m.CpuUsagePercent;
        CpuUsageText = $"{m.CpuUsagePercent:F0}%";

        RamUsagePercent = m.MemoryUsedPercent;
        RamUsageText = $"{FormatHelper.FormatBytes(m.MemoryUsedBytes)} / {FormatHelper.FormatBytes(m.MemoryTotalBytes)} ({m.MemoryUsedPercent:F0}%)";

        SystemDriveUsedPercent = m.SystemDriveUsedPercent;
        SystemDriveFreeText = $"{FormatHelper.FormatBytes(m.SystemDriveFreeBytes)} free";

        RunningProcessesCount = m.RunningProcessCount;
        UptimeText = FormatHelper.FormatUptime(m.Uptime);
    }

    private void ApplyHealthAssessment(SystemHealthAssessment a)
    {
        HealthScore = a.HealthScore;
        HealthStatusLabel = a.StatusLabel;
        HealthSummary = a.Summary;
        StartupAppsCount = a.StartupItemsCount;
        InstalledAppsCount = a.InstalledAppsCount;
        RunningProcessesCount = a.RunningProcessCount;
        SecurityStatusText = a.SecurityStatus;

        IdentifiedIssues.Clear();
        foreach (var issue in a.DetectedIssues)
        {
            IdentifiedIssues.Add(new IssueDisplay(
                issue.Category,
                issue.Title,
                issue.Description,
                issue.Severity.ToString(),
                issue.Recommendation));
        }
    }
}
