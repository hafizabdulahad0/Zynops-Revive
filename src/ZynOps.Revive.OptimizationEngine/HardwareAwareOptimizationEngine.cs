using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.OptimizationEngine;

/// <summary>
/// Generates hardware-aware Windows optimization recommendations tailored to the
/// machine's tier, memory capacity, storage media type, startup load, and disk usage.
/// Never recommends disabling Windows Defender, Windows Firewall, Windows Update, or the page file.
/// </summary>
public sealed class HardwareAwareOptimizationEngine : IOptimizationEngine
{
    private readonly ILogger<HardwareAwareOptimizationEngine> _logger;

    public HardwareAwareOptimizationEngine(ILogger<HardwareAwareOptimizationEngine> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IReadOnlyList<OptimizationRecommendation> AnalyzeAndRecommend(
        HardwareProfile profile,
        SystemHealthAssessment? health = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var recommendations = new List<OptimizationRecommendation>();
        double totalRamGb = profile.Memory.TotalBytes / (1024.0 * 1024.0 * 1024.0);
        bool hasSsdOrNvme = profile.StorageDrives.Any(d => d.MediaType is StorageMediaType.Ssd or StorageMediaType.Nvme);
        bool hasHdd = profile.StorageDrives.Any(d => d.MediaType == StorageMediaType.Hdd);

        AddTierRecommendations(recommendations, profile.Tier);
        AddMemoryRecommendations(recommendations, profile.Tier, totalRamGb);
        AddStorageRecommendations(recommendations, profile, hasSsdOrNvme, hasHdd);
        AddStartupAndDiskUsageRecommendations(recommendations, profile, health);

        _logger.LogInformation(
            "Generated {Count} hardware-aware optimization recommendation(s) for tier {Tier} ({RamGb:F1} GB RAM).",
            recommendations.Count,
            profile.Tier,
            totalRamGb);

        return recommendations;
    }

    private static void AddTierRecommendations(
        List<OptimizationRecommendation> recommendations,
        HardwareTier tier)
    {
        switch (tier)
        {
            case HardwareTier.LowEnd:
                recommendations.Add(new OptimizationRecommendation(
                    Id: "opt-lowend-visual-effects",
                    Title: "Optimize Windows Visual Effects for Best Performance",
                    Category: "UI & Desktop",
                    TargetTier: HardwareTier.LowEnd,
                    Reason: "Low-End hardware benefits from reducing desktop animations, transparency, and shadow rendering overhead.",
                    ExpectedBenefit: "Reduces GPU/DWM memory footprint and improves window responsiveness.",
                    RiskLevel: "Low",
                    OriginalConfig: "VisualFXSetting=0 (Let Windows choose what's best)",
                    ProposedConfig: "VisualFXSetting=2 (Adjust for best performance; keep smooth edges of screen fonts)",
                    RollbackInstructions: "Open SystemPropertiesPerformance.exe, select 'Let Windows choose what's best for my computer', and click Apply."));

                recommendations.Add(new OptimizationRecommendation(
                    Id: "opt-lowend-background-apps",
                    Title: "Restrict Non-Essential Background UWP Apps",
                    Category: "Background Processes",
                    TargetTier: HardwareTier.LowEnd,
                    Reason: "Limiting idle UWP/Store background apps preserves scarce RAM and CPU cycles on entry-level systems.",
                    ExpectedBenefit: "Frees background memory and reduces periodic CPU wakeups.",
                    RiskLevel: "Low",
                    OriginalConfig: "GlobalUserDisabled=0 (Background apps allowed)",
                    ProposedConfig: "GlobalUserDisabled=1 (Restrict non-essential background Store apps while keeping core security active)",
                    RollbackInstructions: "In Windows Settings > Apps > Installed apps, re-enable background permissions or restore GlobalUserDisabled=0."));
                break;

            case HardwareTier.Balanced:
                recommendations.Add(new OptimizationRecommendation(
                    Id: "opt-balanced-power-plan",
                    Title: "Use Balanced Power Plan with Moderate Processor Minimum",
                    Category: "Power & Thermals",
                    TargetTier: HardwareTier.Balanced,
                    Reason: "Balanced systems benefit from responsive boost clocks under load without wasting idle power or heat.",
                    ExpectedBenefit: "Maintains snappy interactive performance while keeping fan noise and thermals controlled.",
                    RiskLevel: "Low",
                    OriginalConfig: "ActivePowerScheme=Default",
                    ProposedConfig: "ActivePowerScheme=Balanced (PROCTHROTTLEMIN=5%, PROCTHROTTLEMAX=100%)",
                    RollbackInstructions: "Run 'powercfg /setactive SCHEME_BALANCED' or restore the previous power plan GUID in Control Panel > Power Options."));

                recommendations.Add(new OptimizationRecommendation(
                    Id: "opt-balanced-delivery-optimization",
                    Title: "Limit Delivery Optimization Peer-to-Peer Uploads",
                    Category: "Network & Bandwidth",
                    TargetTier: HardwareTier.Balanced,
                    Reason: "Keeping Windows Update active while restricting LAN/Internet P2P upload sharing avoids unexpected background bandwidth spikes.",
                    ExpectedBenefit: "Preserves network bandwidth while keeping Windows Update fully enabled and functional.",
                    RiskLevel: "Low",
                    OriginalConfig: "DODownloadMode=1 (HTTP blended with peering behind same NAT)",
                    ProposedConfig: "DODownloadMode=0 (HTTP only, no peer-to-peer upload sharing)",
                    RollbackInstructions: "In Windows Settings > Windows Update > Advanced options > Delivery Optimization, re-enable 'Allow downloads from other PCs'."));
                break;

            case HardwareTier.HighPerformance:
                recommendations.Add(new OptimizationRecommendation(
                    Id: "opt-highperf-power-plan",
                    Title: "Enable High Performance Power Plan",
                    Category: "Power & Thermals",
                    TargetTier: HardwareTier.HighPerformance,
                    Reason: "High-Performance hardware with dedicated GPU and multi-core CPU can sustain higher clock speeds with minimal throttling.",
                    ExpectedBenefit: "Reduces frequency-scaling latency during gaming, compiling, and heavy workloads.",
                    RiskLevel: "Low",
                    OriginalConfig: "ActivePowerScheme=Balanced",
                    ProposedConfig: "ActivePowerScheme=High Performance (SCHEME_MIN)",
                    RollbackInstructions: "Run 'powercfg /setactive SCHEME_BALANCED' or switch back to Balanced in Power Options."));

                recommendations.Add(new OptimizationRecommendation(
                    Id: "opt-highperf-gpu-scheduling",
                    Title: "Enable Hardware-Accelerated GPU Scheduling",
                    Category: "Graphics & Latency",
                    TargetTier: HardwareTier.HighPerformance,
                    Reason: "Modern dedicated GPUs on High-Performance systems can manage their own video memory scheduling directly.",
                    ExpectedBenefit: "Lowers frame-delivery latency and reduces CPU scheduling overhead in GPU-bound workloads.",
                    RiskLevel: "Low",
                    OriginalConfig: "HwSchMode=1 (Disabled or default)",
                    ProposedConfig: "HwSchMode=2 (Hardware-accelerated GPU scheduling enabled)",
                    RollbackInstructions: "Open Settings > System > Display > Graphics > Default graphics settings, toggle off Hardware-accelerated GPU scheduling, and reboot."));
                break;
        }
    }

    private static void AddMemoryRecommendations(
        List<OptimizationRecommendation> recommendations,
        HardwareTier tier,
        double totalRamGb)
    {
        if (totalRamGb < 8.5)
        {
            recommendations.Add(new OptimizationRecommendation(
                Id: "opt-ram-browser-efficiency",
                Title: "Enable Memory Saver & Sleeping Tabs in Browsers",
                Category: "Memory",
                TargetTier: tier,
                Reason: $"System has {totalRamGb:F1} GB RAM; inactive browser tabs are a primary cause of memory pressure and paging.",
                ExpectedBenefit: "Reclaims hundreds of megabytes of RAM from idle tabs without touching the Windows page file.",
                RiskLevel: "Low",
                OriginalConfig: "BrowserTabSleeping=Disabled",
                ProposedConfig: "BrowserTabSleeping=Enabled (30-minute idle timeout)",
                RollbackInstructions: "Disable Memory Saver / Sleeping Tabs in your browser's Performance settings."));
        }
        else if (totalRamGb >= 15.0)
        {
            recommendations.Add(new OptimizationRecommendation(
                Id: "opt-ram-standby-awareness",
                Title: "Preserve System-Managed Page File & Large File Cache",
                Category: "Memory",
                TargetTier: tier,
                Reason: $"With {totalRamGb:F1} GB RAM, Windows can cache frequently used files effectively while keeping a system-managed page file for crash dumps and commit stability.",
                ExpectedBenefit: "Improves I/O cache hit rate without risking out-of-commit-limit crashes.",
                RiskLevel: "Low",
                OriginalConfig: "PagingFiles=SystemManaged",
                ProposedConfig: "PagingFiles=SystemManaged (Retained; LargeSystemCache=0 for desktop responsiveness)",
                RollbackInstructions: "No destructive change made; verify 'Automatically manage paging file size for all drives' remains checked in System Properties."));
        }
    }

    private static void AddStorageRecommendations(
        List<OptimizationRecommendation> recommendations,
        HardwareProfile profile,
        bool hasSsdOrNvme,
        bool hasHdd)
    {
        if (hasSsdOrNvme)
        {
            recommendations.Add(new OptimizationRecommendation(
                Id: "opt-storage-ssd-trim",
                Title: "Verify Scheduled SSD/NVMe TRIM Optimization",
                Category: "Storage",
                TargetTier: profile.Tier,
                Reason: "SSD/NVMe drives require periodic TRIM (Retrim) rather than traditional defragmentation to maintain write speeds.",
                ExpectedBenefit: "Sustains SSD/NVMe write throughput and reduces unnecessary wear.",
                RiskLevel: "Low",
                OriginalConfig: "DisableDeleteNotify=Default",
                ProposedConfig: "DisableDeleteNotify=0 (TRIM enabled) and weekly Retrim schedule via Optimize Drives",
                RollbackInstructions: "Run 'fsutil behavior set DisableDeleteNotify 1' only if troubleshooting legacy storage controllers (not recommended for SSDs)."));
        }

        if (hasHdd && !hasSsdOrNvme)
        {
            recommendations.Add(new OptimizationRecommendation(
                Id: "opt-storage-hdd-indexing",
                Title: "Scope Windows Search Indexing to User Libraries Only",
                Category: "Storage",
                TargetTier: profile.Tier,
                Reason: "On HDD-only systems, broad background indexing competes with interactive disk reads and slows boot/app launches.",
                ExpectedBenefit: "Reduces sustained HDD queue depth and 100% disk-active spikes.",
                RiskLevel: "Low",
                OriginalConfig: "SearchIndexScope=Broad",
                ProposedConfig: "SearchIndexScope=UserLibrariesAndStartMenu (keep WSearch active for Start Menu)",
                RollbackInstructions: "Open Indexing Options in Control Panel and re-add any excluded folders."));
        }
    }

    private static void AddStartupAndDiskUsageRecommendations(
        List<OptimizationRecommendation> recommendations,
        HardwareProfile profile,
        SystemHealthAssessment? health)
    {
        if (health is not null && health.StartupItemsCount >= 8)
        {
            recommendations.Add(new OptimizationRecommendation(
                Id: "opt-startup-trim",
                Title: "Disable Non-Essential Third-Party Startup Items",
                Category: "Startup",
                TargetTier: profile.Tier,
                Reason: $"{health.StartupItemsCount} startup items were detected, increasing login time and baseline memory usage.",
                ExpectedBenefit: "Shortens boot-to-desktop time and lowers idle RAM consumption.",
                RiskLevel: "Low",
                OriginalConfig: $"StartupItemsCount={health.StartupItemsCount}",
                ProposedConfig: "Disable non-essential third-party updaters and tray launchers (keep security and driver utilities enabled)",
                RollbackInstructions: "Re-enable any disabled startup entry in ZynOps Revive Startup Manager or Task Manager > Startup apps."));
        }

        var highUsageVolume = profile.StorageDrives
            .SelectMany(d => d.Volumes)
            .FirstOrDefault(v => v.UsedPercent >= 80.0);

        if (highUsageVolume is not null)
        {
            recommendations.Add(new OptimizationRecommendation(
                Id: "opt-disk-storage-sense",
                Title: $"Enable Storage Sense & Clean Temporary Files on {highUsageVolume.DriveLetter}",
                Category: "Storage",
                TargetTier: profile.Tier,
                Reason: $"Volume {highUsageVolume.DriveLetter} is at {highUsageVolume.UsedPercent:F1}% capacity, which can degrade NTFS performance and block updates.",
                ExpectedBenefit: "Reclaims temporary/cache space automatically and maintains healthy free-space headroom.",
                RiskLevel: "Low",
                OriginalConfig: $"Volume {highUsageVolume.DriveLetter} Used={highUsageVolume.UsedPercent:F1}%, StorageSense=Manual",
                ProposedConfig: "StorageSense=Enabled (Clean temporary files & Recycle Bin > 30 days)",
                RollbackInstructions: "Disable Storage Sense in Windows Settings > System > Storage."));
        }
    }
}
