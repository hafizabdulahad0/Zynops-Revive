using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Infrastructure.Persistence;
using ZynOps.Revive.OptimizationEngine;
using ZynOps.Revive.RecoveryEngine;

namespace ZynOps.Revive.UnitTests;

public sealed class OptimizationAndRecoveryTests
{
    private static HardwareProfile CreateProfile(
        HardwareTier tier,
        double ramGb,
        StorageMediaType mediaType,
        double systemDriveUsedPercent = 45.0)
    {
        ulong totalRam = (ulong)(ramGb * 1024 * 1024 * 1024);
        var cpu = new CpuInfo("Test CPU", "GenuineIntel", 6, 12, 3600, "X64", 15);
        var mem = new MemoryInfo(totalRam, totalRam / 2, totalRam / 2, 50, []);
        var gpus = tier == HardwareTier.HighPerformance
            ? new[] { new GpuInfo("NVIDIA RTX 3070", "32.0", 8UL * 1024 * 1024 * 1024, "NVIDIA", "OK") }
            : new[] { new GpuInfo("Intel UHD", "1.0", 512UL * 1024 * 1024, "Intel", "OK") };

        var volume = new VolumeInfo("C:", "OS", "NTFS", 500UL * 1024 * 1024 * 1024, 100UL * 1024 * 1024 * 1024, 400UL * 1024 * 1024 * 1024, systemDriveUsedPercent, true);
        var drives = new[]
        {
            new StorageDriveInfo("0", "System Drive", mediaType, 500UL * 1024 * 1024 * 1024, "SATA", "OK", [volume])
        };

        var mobo = new MotherboardInfo("ASUS", "TestBoard", "1.0");
        var os = new WindowsOsInfo("Windows 11 Pro", "10.0.22631", "23H2", 22631, 1, "X64", DateTimeOffset.UtcNow.AddHours(-2), true, false, "Supported");

        return new HardwareProfile(
            DateTimeOffset.UtcNow,
            "TEST-PC",
            cpu,
            mem,
            gpus,
            drives,
            mobo,
            os,
            tier,
            $"{tier} test profile");
    }

    [Theory]
    [InlineData(HardwareTier.LowEnd, 4.0, StorageMediaType.Hdd)]
    [InlineData(HardwareTier.Balanced, 16.0, StorageMediaType.Ssd)]
    [InlineData(HardwareTier.HighPerformance, 32.0, StorageMediaType.Nvme)]
    public void AnalyzeAndRecommend_ReturnsTierSpecificAndSafeRecommendations(
        HardwareTier tier,
        double ramGb,
        StorageMediaType mediaType)
    {
        var engine = new HardwareAwareOptimizationEngine(NullLogger<HardwareAwareOptimizationEngine>.Instance);
        var profile = CreateProfile(tier, ramGb, mediaType);

        var recommendations = engine.AnalyzeAndRecommend(profile);

        recommendations.Should().NotBeEmpty();
        recommendations.Should().Contain(r => r.TargetTier == tier);

        foreach (var rec in recommendations)
        {
            rec.Id.Should().NotBeNullOrWhiteSpace();
            rec.Title.Should().NotBeNullOrWhiteSpace();
            rec.Category.Should().NotBeNullOrWhiteSpace();
            rec.Reason.Should().NotBeNullOrWhiteSpace();
            rec.ExpectedBenefit.Should().NotBeNullOrWhiteSpace();
            rec.RiskLevel.Should().NotBeNullOrWhiteSpace();
            rec.OriginalConfig.Should().NotBeNullOrWhiteSpace();
            rec.ProposedConfig.Should().NotBeNullOrWhiteSpace();
            rec.RollbackInstructions.Should().NotBeNullOrWhiteSpace();

            string combined = $"{rec.Title} {rec.Reason} {rec.ProposedConfig}".ToLowerInvariant();
            combined.Should().NotContain("disable defender");
            combined.Should().NotContain("disable windows defender");
            combined.Should().NotContain("disable firewall");
            combined.Should().NotContain("disable windows update");
            combined.Should().NotContain("disable page file");
            combined.Should().NotContain("disable paging file");
        }
    }

    [Fact]
    public void AnalyzeAndRecommend_IncludesStartupAndDiskRecommendations_WhenThresholdsExceeded()
    {
        var engine = new HardwareAwareOptimizationEngine(NullLogger<HardwareAwareOptimizationEngine>.Instance);
        var profile = CreateProfile(HardwareTier.Balanced, 16.0, StorageMediaType.Ssd, systemDriveUsedPercent: 88.5);
        var health = new SystemHealthAssessment(
            HealthScore: 72,
            StatusLabel: "Fair",
            Summary: "Elevated startup load",
            StartupItemsCount: 14,
            InstalledAppsCount: 40,
            RunningProcessCount: 110,
            SecurityStatus: "Protected",
            DetectedIssues: []);

        var recommendations = engine.AnalyzeAndRecommend(profile, health);

        recommendations.Should().Contain(r => r.Category == "Startup");
        recommendations.Should().Contain(r => r.Id == "opt-disk-storage-sense");
    }

    [Fact]
    public async Task SqliteRecoveryManager_CreateListAndRestoreLifecycle_WorksWithTempDatabase()
    {
        string tempDbPath = Path.Combine(Path.GetTempPath(), $"zynops-recovery-test-{Guid.NewGuid():N}.db");

        try
        {
            var dbService = new SqliteDatabaseService(NullLogger<SqliteDatabaseService>.Instance, tempDbPath);
            await dbService.InitializeAsync();

            var auditLogger = Substitute.For<IAuditLogger>();
            var manager = new SqliteRecoveryManager(
                dbService,
                auditLogger,
                NullLogger<SqliteRecoveryManager>.Instance);

            long snapshotId = await manager.CreateSnapshotAsync(
                operationType: "StartupToggle",
                moduleName: "StartupManager",
                description: "Disabled OneDrive auto-start",
                originalConfigJson: "{\"enabled\":true}",
                newConfigJson: "{\"enabled\":false}");

            snapshotId.Should().BeGreaterThan(0);

            var snapshots = await manager.GetSnapshotsAsync();
            snapshots.Should().ContainSingle();
            snapshots[0].Id.Should().Be(snapshotId);
            snapshots[0].OperationType.Should().Be("StartupToggle");
            snapshots[0].ModuleName.Should().Be("StartupManager");
            snapshots[0].IsRestored.Should().BeFalse();
            snapshots[0].RestoredAt.Should().BeNull();

            bool restored = await manager.MarkSnapshotRestoredAsync(snapshotId);
            restored.Should().BeTrue();

            var updatedSnapshots = await manager.GetSnapshotsAsync();
            updatedSnapshots.Should().ContainSingle();
            updatedSnapshots[0].IsRestored.Should().BeTrue();
            updatedSnapshots[0].RestoredAt.Should().NotBeNull();

            bool missingRestored = await manager.MarkSnapshotRestoredAsync(999999);
            missingRestored.Should().BeFalse();

            await auditLogger.Received().LogOperationAsync(
                "RecoveryEngine",
                "CreateSnapshot",
                Arg.Any<string>(),
                "Success",
                Arg.Any<CancellationToken>());

            await auditLogger.Received().LogOperationAsync(
                "RecoveryEngine",
                "MarkSnapshotRestored",
                Arg.Any<string>(),
                "Success",
                Arg.Any<CancellationToken>());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDbPath))
            {
                File.Delete(tempDbPath);
            }
        }
    }
}
