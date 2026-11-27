# API & Module Contracts — ZynOps Revive

All core contracts live in `ZynOps.Revive.Core.Interfaces` and use `Task` + `CancellationToken` for non-blocking, cancellable execution.

```csharp
namespace ZynOps.Revive.Core.Interfaces;

public interface IHardwareDetector
{
    Task<CpuInfo> DetectCpuAsync(CancellationToken ct = default);
    Task<MemoryInfo> DetectMemoryAsync(CancellationToken ct = default);
    Task<IReadOnlyList<GpuInfo>> DetectGpusAsync(CancellationToken ct = default);
    Task<IReadOnlyList<StorageDriveInfo>> DetectStorageAsync(CancellationToken ct = default);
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
    Task<bool> RequestElevationAsync(string reason, CancellationToken ct = default);
}

public interface ISystemScanner
{
    event EventHandler<ScanProgressEventArgs>? ProgressChanged;
    Task<ScanSummary> RunScanAsync(ScanType scanType, CancellationToken ct = default);
}

public interface ICleanupEngine
{
    Task<IReadOnlyList<CleanupCandidate>> IdentifyJunkAsync(CancellationToken ct = default);
    Task<CleanupExecutionResult> ExecuteCleanupAsync(IEnumerable<CleanupCandidate> approvedItems, CancellationToken ct = default);
}

public interface IStartupManager
{
    Task<IReadOnlyList<StartupEntry>> GetStartupItemsAsync(CancellationToken ct = default);
    Task<bool> SetStartupEnabledAsync(StartupEntry entry, bool enabled, CancellationToken ct = default);
}

public interface IProcessAnalyzer
{
    Task<IReadOnlyList<ProcessInfo>> GetRunningProcessesAsync(CancellationToken ct = default);
}

public interface IServiceManager
{
    Task<IReadOnlyList<WindowsServiceInfo>> GetServicesAsync(CancellationToken ct = default);
}

public interface IApplicationManager
{
    Task<IReadOnlyList<InstalledApplication>> GetInstalledApplicationsAsync(CancellationToken ct = default);
}

public interface ISecurityEngine
{
    Task<SecurityStatusSummary> GetSecurityStatusAsync(CancellationToken ct = default);
}

public interface IRepairEngine
{
    Task<RepairCommandResult> RunDiagnosticAsync(RepairOperation operation, CancellationToken ct = default);
}

public interface IOptimizationEngine
{
    Task<IReadOnlyList<OptimizationRecommendation>> AnalyzeAsync(HardwareProfile profile, CancellationToken ct = default);
}

public interface IRecoveryManager
{
    Task<IReadOnlyList<ConfigurationSnapshot>> GetSnapshotsAsync(CancellationToken ct = default);
    Task<bool> RestoreSnapshotAsync(long snapshotId, CancellationToken ct = default);
}

public interface IUpdateAssessment
{
    Task<WindowsCompatibilityReport> AssessSystemAsync(CancellationToken ct = default);
}
```
