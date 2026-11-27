using System.Text;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.UpdateManager;

/// <summary>
/// Offline, deterministic diagnostic assistant that answers PC health, performance,
/// and Windows lifecycle questions using actual captured telemetry and hardware profiles.
/// Never executes shell commands or modifies system state.
/// </summary>
public sealed class LocalDiagnosticAiAssistant : IAiDiagnosticAssistant
{
    private const string DefaultSafetyNote =
        "Offline read-only analysis based on captured hardware, live telemetry, and scan data. No commands were executed and no system changes were made.";

    private readonly ILogger<LocalDiagnosticAiAssistant> _logger;

    public LocalDiagnosticAiAssistant(ILogger<LocalDiagnosticAiAssistant> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<AiDiagnosticResponse> AskAsync(
        string question,
        HardwareProfile profile,
        LiveSystemMetrics metrics,
        SystemHealthAssessment? health,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(metrics);
        ct.ThrowIfCancellationRequested();

        string normalized = (question ?? string.Empty).Trim().ToLowerInvariant();
        _logger.LogDebug("Evaluating offline diagnostic question ({Length} chars).", normalized.Length);

        var evidence = new List<string>();
        var actions = new List<string>();
        var answerBuilder = new StringBuilder();

        bool asksSlow = ContainsAny(normalized, "slow", "lag", "sluggish", "freeze", "stutter", "performance", "bottleneck");
        bool asksRam = ContainsAny(normalized, "ram", "memory", "oom", "pagefile");
        bool asksCpu = ContainsAny(normalized, "cpu", "processor", "load", "thermal", "fan");
        bool asksStartup = ContainsAny(normalized, "startup", "boot", "sign in", "turn on");
        bool asksDisk = ContainsAny(normalized, "disk", "storage", "space", "drive", "full", "ssd", "hdd", "clean", "junk");
        bool asksUpdate = ContainsAny(normalized, "update", "upgrade", "windows 10", "windows 11", "win10", "win11", "eos", "esu", "support");
        bool asksSecurity = ContainsAny(normalized, "security", "defender", "virus", "malware", "threat", "safe");

        bool hasSpecificIntent = asksSlow || asksRam || asksCpu || asksStartup || asksDisk || asksUpdate || asksSecurity;

        // Always collect core baseline evidence
        AddCoreEvidence(evidence, profile, metrics, health);

        if (asksSlow || !hasSpecificIntent)
        {
            AppendSlowOrOverviewDiagnosis(answerBuilder, actions, profile, metrics, health);
        }

        if (asksRam && !asksSlow)
        {
            AppendRamDiagnosis(answerBuilder, actions, profile, metrics);
        }

        if (asksCpu && !asksSlow)
        {
            AppendCpuDiagnosis(answerBuilder, actions, profile, metrics);
        }

        if (asksStartup)
        {
            AppendStartupDiagnosis(answerBuilder, actions, profile, metrics, health);
        }

        if (asksDisk && !asksSlow)
        {
            AppendDiskDiagnosis(answerBuilder, actions, profile, metrics);
        }

        if (asksUpdate)
        {
            AppendUpdateDiagnosis(answerBuilder, actions, profile);
        }

        if (asksSecurity)
        {
            AppendSecurityDiagnosis(answerBuilder, actions, health);
        }

        if (actions.Count == 0)
        {
            actions.Add("Run a Full System Audit in System Scanner to refresh health diagnostics.");
        }

        var response = new AiDiagnosticResponse(
            Answer: answerBuilder.ToString().Trim(),
            EvidenceUsed: evidence.Distinct(StringComparer.Ordinal).ToList(),
            RecommendedActions: actions.Distinct(StringComparer.Ordinal).ToList(),
            SafetyNote: DefaultSafetyNote);

        return Task.FromResult(response);
    }

    private static void AddCoreEvidence(
        List<string> evidence,
        HardwareProfile profile,
        LiveSystemMetrics metrics,
        SystemHealthAssessment? health)
    {
        evidence.Add($"CPU: {profile.Cpu.Name} ({profile.Cpu.PhysicalCores}C/{profile.Cpu.LogicalProcessors}T) at {metrics.CpuUsagePercent:F1}% load");
        evidence.Add($"Memory: {FormatHelper.FormatBytes(metrics.MemoryUsedBytes)} / {FormatHelper.FormatBytes(metrics.MemoryTotalBytes)} ({metrics.MemoryUsedPercent:F1}% used)");
        evidence.Add($"System Drive: {metrics.SystemDriveUsedPercent:F1}% used ({FormatHelper.FormatBytes(metrics.SystemDriveFreeBytes)} free)");
        evidence.Add($"Hardware Tier: {profile.Tier} — {profile.TierReason}");
        evidence.Add($"OS: {profile.WindowsOs.EditionName} {profile.WindowsOs.DisplayVersion} (Build {profile.WindowsOs.BuildNumber}.{profile.WindowsOs.Ubr})");
        evidence.Add($"Uptime: {FormatHelper.FormatUptime(metrics.Uptime)}, Running Processes: {metrics.RunningProcessCount}");

        if (health is not null)
        {
            evidence.Add($"Health Score: {health.HealthScore}/100 ({health.StatusLabel}), Startup Items: {health.StartupItemsCount}, Security: {health.SecurityStatus}");
        }
    }

    private static void AppendSlowOrOverviewDiagnosis(
        StringBuilder sb,
        List<string> actions,
        HardwareProfile profile,
        LiveSystemMetrics metrics,
        SystemHealthAssessment? health)
    {
        var bottlenecks = new List<string>();

        if (metrics.MemoryUsedPercent >= 80.0)
        {
            bottlenecks.Add($"high memory pressure ({metrics.MemoryUsedPercent:F1}% used; {FormatHelper.FormatBytes(metrics.MemoryUsedBytes)} of {FormatHelper.FormatBytes(metrics.MemoryTotalBytes)})");
            actions.Add("Open Process Manager to close non-essential memory-heavy applications (save open work first to avoid data loss).");
        }

        if (metrics.CpuUsagePercent >= 75.0)
        {
            bottlenecks.Add($"elevated CPU usage ({metrics.CpuUsagePercent:F1}% across {profile.Cpu.LogicalProcessors} logical processors)");
            actions.Add("Check Process Manager and sort by CPU to identify background tasks consuming processor time.");
        }

        if (metrics.SystemDriveUsedPercent >= 85.0)
        {
            bottlenecks.Add($"low system drive free space ({metrics.SystemDriveUsedPercent:F1}% full, only {FormatHelper.FormatBytes(metrics.SystemDriveFreeBytes)} free)");
            actions.Add("Use Junk Cleaner to safely remove temporary files and browser caches without touching personal documents.");
        }

        bool hasOnlyHdd = profile.StorageDrives.Count > 0
            && profile.StorageDrives.All(d => d.MediaType is StorageMediaType.Hdd or StorageMediaType.Unknown);
        if (hasOnlyHdd)
        {
            bottlenecks.Add("no SSD/NVMe detected (HDD storage significantly slows Windows responsiveness)");
            actions.Add("Consider migrating the OS to an SSD or NVMe drive for the largest responsiveness gain.");
        }

        if (metrics.Uptime.TotalDays >= 7)
        {
            bottlenecks.Add($"long system uptime ({FormatHelper.FormatUptime(metrics.Uptime)} without reboot)");
            actions.Add("Restart Windows to clear kernel memory leaks and apply pending updates.");
        }

        if (health is not null && health.StartupItemsCount > 10)
        {
            bottlenecks.Add($"high startup item count ({health.StartupItemsCount} items)");
            actions.Add("Open Startup Manager to disable non-essential startup entries.");
        }

        if (bottlenecks.Count > 0)
        {
            sb.AppendLine($"Detected primary performance factors on {profile.MachineName}: {string.Join("; ", bottlenecks)}.");
            sb.AppendLine("Risk note: Closing background processes abruptly can discard unsaved work, and running with under 15% free system drive space can cause Windows Update failures and virtual memory paging slowdowns.");
        }
        else
        {
            sb.AppendLine(
                $"System telemetry on {profile.MachineName} looks balanced right now (CPU {metrics.CpuUsagePercent:F1}%, RAM {metrics.MemoryUsedPercent:F1}%, System Drive {metrics.SystemDriveUsedPercent:F1}% used, {profile.Tier} tier).");
            if (health is not null && health.DetectedIssues.Count > 0)
            {
                sb.AppendLine($"However, the latest health scan flagged {health.DetectedIssues.Count} issue(s) with a Health Score of {health.HealthScore}/100 ({health.StatusLabel}).");
                actions.Add("Review the flagged items in System Scanner and apply safe remediations.");
            }
        }
    }

    private static void AppendRamDiagnosis(
        StringBuilder sb,
        List<string> actions,
        HardwareProfile profile,
        LiveSystemMetrics metrics)
    {
        string used = FormatHelper.FormatBytes(metrics.MemoryUsedBytes);
        string total = FormatHelper.FormatBytes(metrics.MemoryTotalBytes);

        sb.AppendLine(
            $"Memory usage is currently {metrics.MemoryUsedPercent:F1}% ({used} used of {total} total) across {metrics.RunningProcessCount} running processes on a {profile.Tier} system.");

        if (metrics.MemoryUsedPercent >= 80.0)
        {
            sb.AppendLine("Risk: Above 80% RAM utilization, Windows relies heavily on the disk pagefile, which causes noticeable UI stuttering and application stalls.");
            actions.Add("Open Process Manager to review top memory consumers and close unused browser tabs or background apps.");
            actions.Add("Open Startup Manager to prevent heavy apps from launching automatically at sign-in.");
        }
        else
        {
            sb.AppendLine("Memory headroom is currently within a healthy range.");
        }
    }

    private static void AppendCpuDiagnosis(
        StringBuilder sb,
        List<string> actions,
        HardwareProfile profile,
        LiveSystemMetrics metrics)
    {
        sb.AppendLine(
            $"CPU ({profile.Cpu.Name}, {profile.Cpu.PhysicalCores} physical cores / {profile.Cpu.LogicalProcessors} logical processors) is at {metrics.CpuUsagePercent:F1}% load with {metrics.RunningProcessCount} active processes.");

        if (metrics.CpuUsagePercent >= 75.0)
        {
            sb.AppendLine("Risk: Sustained high CPU load increases thermal throttling, fan noise, and input lag.");
            actions.Add("Open Process Manager to identify which process is driving CPU load before taking any action.");
        }
    }

    private static void AppendStartupDiagnosis(
        StringBuilder sb,
        List<string> actions,
        HardwareProfile profile,
        LiveSystemMetrics metrics,
        SystemHealthAssessment? health)
    {
        string startupCountText = health is not null
            ? $"{health.StartupItemsCount} startup item(s) recorded"
            : "startup item count not yet scanned";

        bool hasSsd = profile.StorageDrives.Any(d => d.MediaType is StorageMediaType.Ssd or StorageMediaType.Nvme);
        string storageNote = hasSsd ? "SSD/NVMe storage present" : "HDD-only storage (slower boot I/O)";

        sb.AppendLine(
            $"Startup analysis: {startupCountText}, {storageNote}, last boot {profile.WindowsOs.LastBootTime:yyyy-MM-dd HH:mm}, current uptime {FormatHelper.FormatUptime(metrics.Uptime)}.");
        sb.AppendLine("Risk note: Disabling unfamiliar Microsoft or security drivers at startup can impair hardware or protection; only disable third-party user apps you recognize.");

        actions.Add("Open Startup Manager to review and disable non-essential third-party startup apps.");
    }

    private static void AppendDiskDiagnosis(
        StringBuilder sb,
        List<string> actions,
        HardwareProfile profile,
        LiveSystemMetrics metrics)
    {
        string free = FormatHelper.FormatBytes(metrics.SystemDriveFreeBytes);
        sb.AppendLine(
            $"System drive usage is {metrics.SystemDriveUsedPercent:F1}% with {free} free.");

        if (metrics.SystemDriveUsedPercent >= 85.0)
        {
            sb.AppendLine("Risk: Low free space on the system drive can block Windows Updates, shrink pagefile headroom, and degrade SSD write performance.");
            actions.Add("Run Junk Cleaner to preview and clean temporary files, caches, and Recycle Bin safely.");
        }
    }

    private static void AppendUpdateDiagnosis(
        StringBuilder sb,
        List<string> actions,
        HardwareProfile profile)
    {
        var os = profile.WindowsOs;
        if (os.IsWindows11)
        {
            sb.AppendLine(
                $"This PC is running Windows 11 ({os.EditionName}, {os.DisplayVersion}, Build {os.BuildNumber}.{os.Ubr}). {os.SupportStatusNote}");
            actions.Add("Use the Windows Update & Upgrade Assistant view to verify TPM 2.0, Secure Boot, and update readiness.");
        }
        else
        {
            string eosNote = os.IsEndOfStandardSupport
                ? "Windows 10 has reached End of Standard Support (EOS), meaning standard monthly security patches have ended unless enrolled in Extended Security Updates (ESU)."
                : os.SupportStatusNote;

            sb.AppendLine(
                $"This PC is running {os.EditionName} ({os.DisplayVersion}, Build {os.BuildNumber}.{os.Ubr}). {eosNote}");
            sb.AppendLine("Risk: Staying on an unsupported OS without ESU increases exposure to unpatched security vulnerabilities. ZynOps Revive never bypasses Microsoft's Windows 11 requirements.");
            actions.Add("Run the Windows Update & Upgrade Assistant to check official TPM 2.0, Secure Boot, RAM (4 GB+), and Storage (64 GB+) eligibility.");
        }
    }

    private static void AppendSecurityDiagnosis(
        StringBuilder sb,
        List<string> actions,
        SystemHealthAssessment? health)
    {
        if (health is null)
        {
            sb.AppendLine("No SystemHealthAssessment snapshot was provided for security status.");
            actions.Add("Open Security Center or run a System Scan to check Microsoft Defender real-time protection and signature status.");
            return;
        }

        sb.AppendLine($"Reported security status: {health.SecurityStatus} (Overall Health Score: {health.HealthScore}/100).");
        var securityIssues = health.DetectedIssues
            .Where(i => i.Category.Contains("Security", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (securityIssues.Count > 0)
        {
            sb.AppendLine($"Flagged security issues: {string.Join("; ", securityIssues.Select(i => i.Title))}.");
        }

        actions.Add("Open Security Center to verify Defender real-time protection and run a Quick Scan if needed.");
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        foreach (string keyword in keywords)
        {
            if (text.Contains(keyword, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
