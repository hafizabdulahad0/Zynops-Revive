using System.Management;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.SystemScanner;

public sealed class QuickSystemOverviewProvider : IQuickSystemOverviewProvider
{
    private readonly ILogger<QuickSystemOverviewProvider> _logger;

    public QuickSystemOverviewProvider(ILogger<QuickSystemOverviewProvider> logger)
    {
        _logger = logger;
    }

    public Task<SystemHealthAssessment> AssessCurrentHealthAsync(
        HardwareProfile hardware,
        LiveSystemMetrics metrics,
        CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        var issues = new List<ScanIssue>();
        int score = 100;

        int startupCount = CountStartupEntries();
        int installedAppsCount = CountInstalledApplications();
        var (defenderActive, securityStatus) = CheckDefenderStatus();

        // Real checks based on actual system measurements
        if (metrics.SystemDriveUsedPercent >= 90)
        {
            score -= 20;
            issues.Add(new ScanIssue(
                "Storage",
                "System drive is critically low on space",
                $"System drive is {metrics.SystemDriveUsedPercent:F1}% full.",
                IssueSeverity.High,
                "Run Smart Junk Cleaner or free up disk space."));
        }
        else if (metrics.SystemDriveUsedPercent >= 80)
        {
            score -= 10;
            issues.Add(new ScanIssue(
                "Storage",
                "System drive storage is getting high",
                $"System drive is {metrics.SystemDriveUsedPercent:F1}% full.",
                IssueSeverity.Medium,
                "Review temporary files and large unused applications."));
        }

        if (metrics.MemoryUsedPercent >= 85)
        {
            score -= 15;
            issues.Add(new ScanIssue(
                "Memory",
                "High RAM utilization detected",
                $"Memory usage is currently {metrics.MemoryUsedPercent:F1}%.",
                IssueSeverity.Medium,
                "Inspect active processes and reduce startup applications."));
        }

        if (startupCount >= 12)
        {
            score -= 8;
            issues.Add(new ScanIssue(
                "Startup",
                "Many startup entries detected",
                $"{startupCount} startup entries found across Registry and Startup folders.",
                IssueSeverity.Low,
                "Review Startup Manager to disable non-essential auto-launch items."));
        }

        if (!defenderActive)
        {
            score -= 15;
            issues.Add(new ScanIssue(
                "Security",
                "Microsoft Defender real-time protection status needs attention",
                securityStatus,
                IssueSeverity.High,
                "Open Security Center or Windows Security to verify active protection."));
        }

        if (hardware.WindowsOs.IsEndOfStandardSupport)
        {
            score -= 5;
            issues.Add(new ScanIssue(
                "Windows Update",
                "Windows 10 standard support ended",
                hardware.WindowsOs.SupportStatusNote,
                IssueSeverity.Info,
                "Check Windows Update & Upgrade Assistant for ESU or Windows 11 eligibility."));
        }

        score = Math.Clamp(score, 0, 100);
        string statusLabel = score >= 85 ? "Healthy" : score >= 65 ? "Fair" : "Needs Attention";
        string summary = issues.Count == 0
            ? "No immediate system issues detected from quick hardware & OS checks."
            : $"{issues.Count} item(s) identified during quick system inspection.";

        return new SystemHealthAssessment(
            score,
            statusLabel,
            summary,
            startupCount,
            installedAppsCount,
            metrics.RunningProcessCount,
            securityStatus,
            issues);
    }, ct);

    private static int CountStartupEntries()
    {
        int count = 0;
        string[] runPaths =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"
        ];

        foreach (var path in runPaths)
        {
            try
            {
                using var hkcu = Registry.CurrentUser.OpenSubKey(path);
                if (hkcu is not null) count += hkcu.GetValueNames().Length;
            }
            catch { }

            try
            {
                using var hklm = Registry.LocalMachine.OpenSubKey(path);
                if (hklm is not null) count += hklm.GetValueNames().Length;
            }
            catch { }
        }

        try
        {
            var userStartup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (Directory.Exists(userStartup))
                count += Directory.GetFiles(userStartup).Length;
        }
        catch { }

        return count;
    }

    private static int CountInstalledApplications()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        (RegistryKey Root, string Path)[] keys =
        [
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        ];

        foreach (var (root, path) in keys)
        {
            try
            {
                using var key = root.OpenSubKey(path);
                if (key is null) continue;
                foreach (var subName in key.GetSubKeyNames())
                {
                    using var sub = key.OpenSubKey(subName);
                    var displayName = sub?.GetValue("DisplayName")?.ToString();
                    if (!string.IsNullOrWhiteSpace(displayName))
                        names.Add(displayName.Trim());
                }
            }
            catch { }
        }

        return names.Count;
    }

    private (bool Active, string Status) CheckDefenderStatus()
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
                if (av && rtp) return (true, "Protected (Defender Real-Time Active)");
                if (av) return (false, "Defender Enabled (Real-Time Paused)");
                return (false, "Defender Disabled");
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "MSFT_MpComputerStatus query unavailable");
        }

        return (true, "Windows Security Status Unavailable (Standard User)");
    }
}
