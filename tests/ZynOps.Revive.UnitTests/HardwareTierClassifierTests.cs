using FluentAssertions;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.UnitTests;

public sealed class HardwareTierClassifierTests
{
    [Fact]
    public void Classify_ReturnsLowEnd_WhenRamUnder8GbOrHddOnly()
    {
        var cpu = new CpuInfo("Intel Core i3", "Intel", 2, 4, 2400, "X64", 10);
        var mem = new MemoryInfo(4UL * 1024 * 1024 * 1024, 2UL * 1024 * 1024 * 1024, 2UL * 1024 * 1024 * 1024, 50, []);
        var gpus = new[] { new GpuInfo("Intel UHD", "1.0", 128UL * 1024 * 1024, "Intel", "OK") };
        var drives = new[] { new StorageDriveInfo("0", "WDC HDD", StorageMediaType.Hdd, 500UL * 1024 * 1024 * 1024, "SATA", "OK", []) };

        var (tier, reason) = HardwareTierClassifier.Classify(cpu, mem, gpus, drives);

        tier.Should().Be(HardwareTier.LowEnd);
        reason.Should().Contain("Low-End");
    }

    [Fact]
    public void Classify_ReturnsBalanced_When16GbSsdWithoutDedicatedGpu()
    {
        var cpu = new CpuInfo("Intel Core i5", "Intel", 4, 8, 3200, "X64", 15);
        var mem = new MemoryInfo(16UL * 1024 * 1024 * 1024, 8UL * 1024 * 1024 * 1024, 8UL * 1024 * 1024 * 1024, 50, []);
        var gpus = new[] { new GpuInfo("Intel Iris Xe", "1.0", 512UL * 1024 * 1024, "Intel", "OK") };
        var drives = new[] { new StorageDriveInfo("0", "Samsung SSD", StorageMediaType.Ssd, 512UL * 1024 * 1024 * 1024, "NVMe", "OK", []) };

        var (tier, _) = HardwareTierClassifier.Classify(cpu, mem, gpus, drives);

        tier.Should().Be(HardwareTier.Balanced);
    }

    [Fact]
    public void Classify_ReturnsHighPerformance_When16Gb6CoresDedicatedGpuAndSsd()
    {
        var cpu = new CpuInfo("Intel Core i5-8400", "Intel", 6, 6, 2808, "X64", 12);
        var mem = new MemoryInfo(16UL * 1024 * 1024 * 1024, 10UL * 1024 * 1024 * 1024, 6UL * 1024 * 1024 * 1024, 37.5, []);
        var gpus = new[] { new GpuInfo("NVIDIA GeForce GTX 1660 SUPER", "32.0", 6UL * 1024 * 1024 * 1024, "NVIDIA", "OK") };
        var drives = new[] { new StorageDriveInfo("0", "NVMe SSD", StorageMediaType.Nvme, 256UL * 1024 * 1024 * 1024, "NVMe", "OK", []) };

        var (tier, _) = HardwareTierClassifier.Classify(cpu, mem, gpus, drives);

        tier.Should().Be(HardwareTier.HighPerformance);
    }
}
