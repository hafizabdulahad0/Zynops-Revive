using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ZynOps.Revive.HardwareDetection;

namespace ZynOps.Revive.IntegrationTests;

public sealed class WindowsHardwareDetectorTests
{
    [Fact]
    public async Task GetFullHardwareProfileAsync_DetectsRealWindowsHardware()
    {
        var detector = new WindowsHardwareDetector(NullLogger<WindowsHardwareDetector>.Instance);

        var profile = await detector.GetFullHardwareProfileAsync();
        var metrics = await detector.GetLiveMetricsAsync();

        profile.Cpu.Name.Should().NotBeNullOrWhiteSpace();
        profile.Cpu.LogicalProcessors.Should().BeGreaterThan(0);
        profile.Memory.TotalBytes.Should().BeGreaterThan(0);
        profile.Gpus.Should().NotBeEmpty();
        profile.StorageDrives.Should().NotBeEmpty();
        profile.WindowsOs.BuildNumber.Should().BeGreaterThan(10000);

        metrics.MemoryTotalBytes.Should().BeGreaterThan(0);
        metrics.RunningProcessCount.Should().BeGreaterThan(5);
        metrics.Uptime.Should().BeGreaterThan(TimeSpan.Zero);
    }
}
