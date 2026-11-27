using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.UpdateManager;

namespace ZynOps.Revive.UnitTests;

public sealed class UpdateAndAiTests
{
    private static HardwareProfile CreateProfile(
        bool isWindows11 = false,
        bool isEndOfStandardSupport = true,
        ulong totalRamBytes = 16UL * 1024 * 1024 * 1024,
        ulong systemDriveTotalBytes = 512UL * 1024 * 1024 * 1024,
        StorageMediaType mediaType = StorageMediaType.Nvme)
    {
        var cpu = new CpuInfo("AMD Ryzen 5 5600", "AuthenticAMD", 6, 12, 3500, "x64", 24.5);
        var memory = new MemoryInfo(totalRamBytes, totalRamBytes / 2, totalRamBytes / 2, 50.0, []);
        var gpus = new[] { new GpuInfo("NVIDIA GeForce RTX 3060", "31.0.15.5123", 12UL * 1024 * 1024 * 1024, "RTX 3060", "OK") };
        var drives = new[]
        {
            new StorageDriveInfo(
                @"\\.\PHYSICALDRIVE0",
                "Samsung SSD 980",
                mediaType,
                systemDriveTotalBytes,
                "NVMe",
                "OK",
                [
                    new VolumeInfo(
                        "C:",
                        "Windows",
                        "NTFS",
                        systemDriveTotalBytes,
                        systemDriveTotalBytes / 2,
                        systemDriveTotalBytes / 2,
                        50.0,
                        IsSystemDrive: true)
                ])
        };
        var motherboard = new MotherboardInfo("ASUS", "TUF B550M", "3402");
        var os = isWindows11
            ? new WindowsOsInfo("Windows 11 Pro", "10.0.22631", "23H2", 22631, 4169, "x64", DateTimeOffset.UtcNow.AddHours(-5), true, false, "Supported")
            : new WindowsOsInfo("Windows 10 Pro", "10.0.19045", "22H2", 19045, 5131, "x64", DateTimeOffset.UtcNow.AddHours(-5), false, isEndOfStandardSupport, "End of Standard Support");

        return new HardwareProfile(
            DateTimeOffset.UtcNow,
            "ZYNOPS-TEST-PC",
            cpu,
            memory,
            gpus,
            drives,
            motherboard,
            os,
            HardwareTier.HighPerformance,
            "High-Performance profile");
    }

    private static LiveSystemMetrics CreateMetrics(
        double cpuPercent = 22.0,
        double memoryPercent = 45.0,
        ulong memoryTotalBytes = 16UL * 1024 * 1024 * 1024,
        double systemDriveUsedPercent = 55.0,
        ulong systemDriveFreeBytes = 200UL * 1024 * 1024 * 1024,
        int runningProcesses = 110,
        TimeSpan? uptime = null)
    {
        ulong usedBytes = (ulong)(memoryTotalBytes * (memoryPercent / 100.0));
        return new LiveSystemMetrics(
            DateTimeOffset.UtcNow,
            cpuPercent,
            usedBytes,
            memoryTotalBytes,
            memoryPercent,
            12.0,
            systemDriveUsedPercent,
            systemDriveFreeBytes,
            runningProcesses,
            uptime ?? TimeSpan.FromHours(6));
    }

    [Fact]
    public void EvaluateCompatibility_ReturnsEligible_WhenWin10MeetsAllOfficialRequirements()
    {
        var profile = CreateProfile(isWindows11: false, isEndOfStandardSupport: true);

        var report = WindowsUpdateAssessmentService.EvaluateCompatibility(
            profile,
            hasTpm20: true,
            isSecureBootEnabled: true);

        report.IsWindows11.Should().BeFalse();
        report.IsWindows10Eos.Should().BeTrue();
        report.HasTpm20.Should().BeTrue();
        report.IsSecureBootEnabled.Should().BeTrue();
        report.MeetsRamRequirement.Should().BeTrue();
        report.MeetsStorageRequirement.Should().BeTrue();
        report.IsWindows11Eligible.Should().BeTrue();
        report.Recommendations.Should().Contain(r => r.Contains("Windows 11 Installation Assistant", StringComparison.OrdinalIgnoreCase));
        report.Recommendations.Should().Contain(r => r.Contains("ESU", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EvaluateCompatibility_ReturnsIneligibleAndNeverBypasses_WhenTpmOrSecureBootMissing()
    {
        var profile = CreateProfile(isWindows11: false, isEndOfStandardSupport: true);

        var report = WindowsUpdateAssessmentService.EvaluateCompatibility(
            profile,
            hasTpm20: false,
            isSecureBootEnabled: false);

        report.IsWindows11Eligible.Should().BeFalse();
        report.HasTpm20.Should().BeFalse();
        report.IsSecureBootEnabled.Should().BeFalse();
        report.Summary.Should().Contain("TPM 2.0");
        report.Summary.Should().Contain("Secure Boot");
        report.Recommendations.Should().Contain(r => r.Contains("does not bypass", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EvaluateCompatibility_ReturnsIneligible_WhenRamOrStorageBelowMinimum()
    {
        var profile = CreateProfile(
            isWindows11: false,
            totalRamBytes: 2UL * 1024 * 1024 * 1024,      // 2 GB < 4 GB
            systemDriveTotalBytes: 32UL * 1024 * 1024 * 1024); // 32 GB < 64 GB

        var report = WindowsUpdateAssessmentService.EvaluateCompatibility(
            profile,
            hasTpm20: true,
            isSecureBootEnabled: true);

        report.MeetsRamRequirement.Should().BeFalse();
        report.MeetsStorageRequirement.Should().BeFalse();
        report.IsWindows11Eligible.Should().BeFalse();
    }

    [Fact]
    public void EvaluateCompatibility_ReportsRunningWindows11_WhenOnWin11()
    {
        var profile = CreateProfile(isWindows11: true, isEndOfStandardSupport: false);

        var report = WindowsUpdateAssessmentService.EvaluateCompatibility(
            profile,
            hasTpm20: true,
            isSecureBootEnabled: true);

        report.IsWindows11.Should().BeTrue();
        report.IsWindows10Eos.Should().BeFalse();
        report.IsWindows11Eligible.Should().BeTrue();
        report.Summary.Should().Contain("Running Windows 11");
    }

    [Fact]
    public async Task AssessSystemAsync_ExecutesWithoutThrowing()
    {
        var service = new WindowsUpdateAssessmentService(NullLogger<WindowsUpdateAssessmentService>.Instance);
        var profile = CreateProfile(isWindows11: true, isEndOfStandardSupport: false);

        var report = await service.AssessSystemAsync(profile);

        report.Should().NotBeNull();
        report.Edition.Should().Be("Windows 11 Pro");
        report.Recommendations.Should().NotBeEmpty();
    }

    [Fact]
    public async Task AskAsync_WhyIsMyPcSlow_CitesBottleneckTelemetryAndSafeActions()
    {
        var assistant = new LocalDiagnosticAiAssistant(NullLogger<LocalDiagnosticAiAssistant>.Instance);
        var profile = CreateProfile(mediaType: StorageMediaType.Hdd);
        var metrics = CreateMetrics(
            cpuPercent: 89.4,
            memoryPercent: 91.2,
            systemDriveUsedPercent: 92.5,
            systemDriveFreeBytes: 15UL * 1024 * 1024 * 1024,
            uptime: TimeSpan.FromDays(10));
        var health = new SystemHealthAssessment(
            HealthScore: 52,
            StatusLabel: "Needs Attention",
            Summary: "High resource pressure",
            StartupItemsCount: 16,
            InstalledAppsCount: 48,
            RunningProcessCount: 145,
            SecurityStatus: "Defender Active",
            DetectedIssues: []);

        var response = await assistant.AskAsync("Why is my PC slow?", profile, metrics, health);

        response.Answer.Should().Contain("91.2%");
        response.Answer.Should().Contain("89.4%");
        response.Answer.Should().Contain("92.5%");
        response.EvidenceUsed.Should().Contain(e => e.Contains("AMD Ryzen 5 5600"));
        response.EvidenceUsed.Should().Contain(e => e.Contains("91.2%"));
        response.EvidenceUsed.Should().Contain(e => e.Contains("Health Score: 52/100"));
        response.RecommendedActions.Should().Contain(a => a.Contains("Process Manager"));
        response.RecommendedActions.Should().Contain(a => a.Contains("Startup Manager"));
        response.RecommendedActions.Should().Contain(a => a.Contains("Junk Cleaner"));
        response.SafetyNote.Should().Contain("No commands were executed");
    }

    [Fact]
    public async Task AskAsync_RamQuestion_CitesMemoryMetrics()
    {
        var assistant = new LocalDiagnosticAiAssistant(NullLogger<LocalDiagnosticAiAssistant>.Instance);
        var profile = CreateProfile();
        var metrics = CreateMetrics(memoryPercent: 84.5);

        var response = await assistant.AskAsync("Why is my RAM usage high?", profile, metrics, null);

        response.Answer.Should().Contain("84.5%");
        response.EvidenceUsed.Should().Contain(e => e.Contains("84.5%"));
        response.RecommendedActions.Should().Contain(a => a.Contains("Process Manager"));
    }

    [Fact]
    public async Task AskAsync_StartupQuestion_CitesStartupItemsAndStorage()
    {
        var assistant = new LocalDiagnosticAiAssistant(NullLogger<LocalDiagnosticAiAssistant>.Instance);
        var profile = CreateProfile();
        var metrics = CreateMetrics();
        var health = new SystemHealthAssessment(80, "Good", "Healthy", 14, 30, 95, "Defender Active", []);

        var response = await assistant.AskAsync("Why is startup slow?", profile, metrics, health);

        response.Answer.Should().Contain("14 startup item(s)");
        response.EvidenceUsed.Should().Contain(e => e.Contains("Startup Items: 14"));
        response.RecommendedActions.Should().Contain(a => a.Contains("Startup Manager"));
    }

    [Fact]
    public async Task AskAsync_UpdateStatusQuestion_CitesOsAndNeverBypassesRequirements()
    {
        var assistant = new LocalDiagnosticAiAssistant(NullLogger<LocalDiagnosticAiAssistant>.Instance);
        var profile = CreateProfile(isWindows11: false, isEndOfStandardSupport: true);
        var metrics = CreateMetrics();

        var response = await assistant.AskAsync("What is my Windows 10/11 update status?", profile, metrics, null);

        response.Answer.Should().Contain("Windows 10 Pro");
        response.Answer.Should().Contain("End of Standard Support");
        response.Answer.Should().Contain("never bypasses");
        response.EvidenceUsed.Should().Contain(e => e.Contains("19045"));
        response.RecommendedActions.Should().Contain(a => a.Contains("Windows Update & Upgrade Assistant"));
    }
}
