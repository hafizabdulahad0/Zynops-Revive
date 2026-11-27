using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.Core.Interfaces;

public interface IHardwareDetector
{
    Task<CpuInfo> DetectCpuAsync(CancellationToken ct = default);
    Task<MemoryInfo> DetectMemoryAsync(CancellationToken ct = default);
    Task<IReadOnlyList<GpuInfo>> DetectGpusAsync(CancellationToken ct = default);
    Task<IReadOnlyList<StorageDriveInfo>> DetectStorageAsync(CancellationToken ct = default);
    Task<MotherboardInfo> DetectMotherboardAsync(CancellationToken ct = default);
    Task<WindowsOsInfo> DetectWindowsInfoAsync(CancellationToken ct = default);
    Task<HardwareProfile> GetFullHardwareProfileAsync(CancellationToken ct = default);
    Task<LiveSystemMetrics> GetLiveMetricsAsync(CancellationToken ct = default);
}

public interface IDatabaseService
{
    string DatabasePath { get; }
    Task InitializeAsync(CancellationToken ct = default);
    Task<string?> GetSettingAsync(string key, CancellationToken ct = default);
    Task SetSettingAsync(string key, string value, CancellationToken ct = default);
    Task SaveHardwareSnapshotAsync(HardwareProfile profile, CancellationToken ct = default);
    Task<DateTimeOffset?> GetLastScanTimestampAsync(CancellationToken ct = default);
    Task SaveScanSummaryAsync(ScanSummary summary, CancellationToken ct = default);
    Task BackupDatabaseAsync(string destinationPath, CancellationToken ct = default);
}

public interface IAuditLogger
{
    Task LogOperationAsync(string module, string operation, string details, string outcome, CancellationToken ct = default);
    Task<IReadOnlyList<AuditLogEntry>> GetRecentLogsAsync(int limit = 100, CancellationToken ct = default);
}

public interface IElevationService
{
    bool IsElevated { get; }
}

public interface IQuickSystemOverviewProvider
{
    Task<SystemHealthAssessment> AssessCurrentHealthAsync(HardwareProfile hardware, LiveSystemMetrics metrics, CancellationToken ct = default);
}

public interface ISystemScanner
{
    event EventHandler<ScanProgressEventArgs>? ProgressChanged;
    Task<ScanSummary> RunScanAsync(ScanType scanType, CancellationToken ct = default);
}

public interface IProcessAnalyzer
{
    Task<IReadOnlyList<ProcessDetailInfo>> GetRunningProcessesAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> TryTerminateProcessAsync(int pid, CancellationToken ct = default);
}

public interface IStartupManager
{
    Task<IReadOnlyList<StartupEntry>> GetStartupItemsAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> SetStartupEnabledAsync(StartupEntry entry, bool enabled, CancellationToken ct = default);
}

public interface IApplicationManager
{
    Task<IReadOnlyList<InstalledApplication>> GetInstalledApplicationsAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> LaunchUninstallerAsync(InstalledApplication app, CancellationToken ct = default);
}

public interface IServiceManager
{
    Task<IReadOnlyList<WindowsServiceInfo>> GetServicesAsync(CancellationToken ct = default);
    ServiceCategory ClassifyService(string serviceName, string executablePath, string displayName);
}

public interface ICleanupEngine
{
    Task<IReadOnlyList<CleanupCandidate>> IdentifyJunkAsync(CancellationToken ct = default);
    Task<CleanupExecutionResult> ExecuteCleanupAsync(IEnumerable<CleanupCandidate> approvedItems, CancellationToken ct = default);
    bool IsProtectedPath(string path);
}
