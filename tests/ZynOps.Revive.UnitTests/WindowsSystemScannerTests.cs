using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.SystemScanner;

namespace ZynOps.Revive.UnitTests;

public sealed class WindowsSystemScannerTests
{
    private readonly IHardwareDetector _hardwareDetector = Substitute.For<IHardwareDetector>();
    private readonly IQuickSystemOverviewProvider _overviewProvider = Substitute.For<IQuickSystemOverviewProvider>();
    private readonly IDatabaseService _databaseService = Substitute.For<IDatabaseService>();
    private readonly IAuditLogger _auditLogger = Substitute.For<IAuditLogger>();

    private WindowsSystemScanner CreateScanner() =>
        new(
            _hardwareDetector,
            _overviewProvider,
            _databaseService,
            _auditLogger,
            NullLogger<WindowsSystemScanner>.Instance);

    private void SetupDefaultMocks(bool isEos = false, double driveUsedPercent = 45, double memUsedPercent = 40)
    {
        var profile = CreateHardwareProfile(isEos);
        var metrics = CreateLiveMetrics(driveUsedPercent, memUsedPercent);
        var assessment = new SystemHealthAssessment(
            HealthScore: 92,
            StatusLabel: "Healthy",
            Summary: "Healthy system",
            StartupItemsCount: 4,
            InstalledAppsCount: 25,
            RunningProcessCount: 80,
            SecurityStatus: "Protected",
            DetectedIssues: isEos
                ? [new ScanIssue("Windows Update", "Windows 10 standard support ended", "EOS note", IssueSeverity.Info, "Upgrade")]
                : []);

        _hardwareDetector.GetFullHardwareProfileAsync(Arg.Any<CancellationToken>()).Returns(profile);
        _hardwareDetector.GetLiveMetricsAsync(Arg.Any<CancellationToken>()).Returns(metrics);
        _hardwareDetector.DetectWindowsInfoAsync(Arg.Any<CancellationToken>()).Returns(profile.WindowsOs);
        _overviewProvider.AssessCurrentHealthAsync(profile, metrics, Arg.Any<CancellationToken>()).Returns(assessment);
    }

    [Theory]
    [InlineData(ScanType.Quick)]
    [InlineData(ScanType.FullSystemAudit)]
    [InlineData(ScanType.Startup)]
    [InlineData(ScanType.Junk)]
    [InlineData(ScanType.Security)]
    [InlineData(ScanType.WindowsHealth)]
    public async Task RunScanAsync_ReportsProgressAndPersistsCompletedScan_ForAllScanTypes(ScanType scanType)
    {
        SetupDefaultMocks();
        var scanner = CreateScanner();
        var progressEvents = new List<ScanProgressEventArgs>();
        scanner.ProgressChanged += (_, args) => progressEvents.Add(args);

        var summary = await scanner.RunScanAsync(scanType);

        summary.ScanType.Should().Be(scanType);
        summary.Status.Should().Be("Completed");
        summary.CompletedAt.Should().BeOnOrAfter(summary.StartedAt);

        progressEvents.Should().NotBeEmpty();
        progressEvents.First().PercentComplete.Should().Be(0);
        progressEvents.Last().PercentComplete.Should().Be(100);
        progressEvents.Select(p => p.PercentComplete).Should().BeInAscendingOrder();

        await _databaseService.Received(1).SaveScanSummaryAsync(
            Arg.Is<ScanSummary>(s => s.ScanType == scanType && s.Status == "Completed"),
            Arg.Any<CancellationToken>());

        await _auditLogger.Received(1).LogOperationAsync(
            "SystemScanner",
            $"RunScan:{scanType}",
            Arg.Any<string>(),
            "Success",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunScanAsync_ThrowsOperationCanceledException_AndDoesNotPersist_WhenAlreadyCancelled()
    {
        SetupDefaultMocks();
        var scanner = CreateScanner();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = async () => await scanner.RunScanAsync(ScanType.Quick, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        await _databaseService.DidNotReceiveWithAnyArgs().SaveScanSummaryAsync(default!, default);
        await _auditLogger.DidNotReceiveWithAnyArgs().LogOperationAsync(default!, default!, default!, default!, default);
    }

    [Fact]
    public async Task RunScanAsync_ThrowsOperationCanceledException_WhenCancelledMidScan()
    {
        using var cts = new CancellationTokenSource();
        var profile = CreateHardwareProfile(isEos: false);
        _hardwareDetector.GetFullHardwareProfileAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                cts.Cancel();
                return Task.FromResult(profile);
            });

        var scanner = CreateScanner();

        var act = async () => await scanner.RunScanAsync(ScanType.FullSystemAudit, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        await _databaseService.DidNotReceiveWithAnyArgs().SaveScanSummaryAsync(default!, default);
    }

    [Fact]
    public async Task RunScanAsync_DetectsDiskMemoryAndWindows10EosIssues_WhenThresholdsExceeded()
    {
        SetupDefaultMocks(isEos: true, driveUsedPercent: 92, memUsedPercent: 91);
        var scanner = CreateScanner();

        var summary = await scanner.RunScanAsync(ScanType.WindowsHealth);

        summary.Issues.Should().Contain(i => i.Category == "Storage" && i.Severity == IssueSeverity.High);
        summary.Issues.Should().Contain(i => i.Category == "Memory" && i.Severity == IssueSeverity.High);
        summary.Issues.Should().Contain(i => i.Category == "Windows Update" && i.Title.Contains("Windows 10"));
    }

    private static HardwareProfile CreateHardwareProfile(bool isEos) =>
        new(
            CapturedAt: DateTimeOffset.UtcNow,
            MachineName: "TEST-PC",
            Cpu: new CpuInfo("Test CPU", "Intel", 6, 12, 3600, "X64", 15),
            Memory: new MemoryInfo(16UL * 1024 * 1024 * 1024, 8UL * 1024 * 1024 * 1024, 8UL * 1024 * 1024 * 1024, 50, []),
            Gpus: [new GpuInfo("Test GPU", "1.0", 4UL * 1024 * 1024 * 1024, "Test", "OK")],
            StorageDrives: [new StorageDriveInfo("0", "Test NVMe", StorageMediaType.Nvme, 512UL * 1024 * 1024 * 1024, "NVMe", "OK", [])],
            Motherboard: new MotherboardInfo("ASUS", "TestBoard", "1.0"),
            WindowsOs: new WindowsOsInfo(
                EditionName: isEos ? "Windows 10 Pro" : "Windows 11 Pro",
                Version: "10.0",
                DisplayVersion: "22H2",
                BuildNumber: isEos ? 19045 : 22631,
                Ubr: 1,
                Architecture: "X64",
                LastBootTime: DateTimeOffset.UtcNow.AddHours(-2),
                IsWindows11: !isEos,
                IsEndOfStandardSupport: isEos,
                SupportStatusNote: isEos ? "Windows 10 standard support ended October 14, 2025." : "Supported"),
            Tier: HardwareTier.HighPerformance,
            TierReason: "High-Performance profile");

    private static LiveSystemMetrics CreateLiveMetrics(double driveUsedPercent, double memUsedPercent) =>
        new(
            Timestamp: DateTimeOffset.UtcNow,
            CpuUsagePercent: 18,
            MemoryUsedBytes: 8UL * 1024 * 1024 * 1024,
            MemoryTotalBytes: 16UL * 1024 * 1024 * 1024,
            MemoryUsedPercent: memUsedPercent,
            GpuUsagePercent: 5,
            SystemDriveUsedPercent: driveUsedPercent,
            SystemDriveFreeBytes: 40UL * 1024 * 1024 * 1024,
            RunningProcessCount: 85,
            Uptime: TimeSpan.FromHours(4));
}
