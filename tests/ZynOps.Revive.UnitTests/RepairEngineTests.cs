using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.RepairEngine;

namespace ZynOps.Revive.UnitTests;

public sealed class RepairEngineTests
{
    private readonly IElevationService _elevationService = Substitute.For<IElevationService>();
    private readonly IAuditLogger _auditLogger = Substitute.For<IAuditLogger>();

    private WindowsRepairEngine CreateSut() =>
        new(_elevationService, _auditLogger, NullLogger<WindowsRepairEngine>.Instance);

    [Fact]
    public void GetAvailableOperations_ReturnsExactAllowlistedCommands()
    {
        var sut = CreateSut();

        var operations = sut.GetAvailableOperations();

        operations.Should().HaveCount(5);

        var expectedSfc = Path.Combine(Environment.SystemDirectory, "sfc.exe");
        var expectedDism = Path.Combine(Environment.SystemDirectory, "dism.exe");

        operations.Should().ContainEquivalentOf(new
        {
            Operation = RepairOperation.SfcVerifyOnly,
            Executable = expectedSfc,
            Arguments = "/verifyonly",
            RequiresElevation = true
        });
        operations.Should().ContainEquivalentOf(new
        {
            Operation = RepairOperation.SfcScanNow,
            Executable = expectedSfc,
            Arguments = "/scannow",
            RequiresElevation = true
        });
        operations.Should().ContainEquivalentOf(new
        {
            Operation = RepairOperation.DismCheckHealth,
            Executable = expectedDism,
            Arguments = "/Online /Cleanup-Image /CheckHealth",
            RequiresElevation = true
        });
        operations.Should().ContainEquivalentOf(new
        {
            Operation = RepairOperation.DismScanHealth,
            Executable = expectedDism,
            Arguments = "/Online /Cleanup-Image /ScanHealth",
            RequiresElevation = true
        });
        operations.Should().ContainEquivalentOf(new
        {
            Operation = RepairOperation.DismRestoreHealth,
            Executable = expectedDism,
            Arguments = "/Online /Cleanup-Image /RestoreHealth",
            RequiresElevation = true
        });
    }

    [Theory]
    [InlineData(RepairOperation.SfcVerifyOnly)]
    [InlineData(RepairOperation.SfcScanNow)]
    [InlineData(RepairOperation.DismCheckHealth)]
    [InlineData(RepairOperation.DismScanHealth)]
    [InlineData(RepairOperation.DismRestoreHealth)]
    public async Task RunDiagnosticAsync_WhenNotElevated_ReturnsElevationRequiredWithoutSpawningProcess(
        RepairOperation operation)
    {
        _elevationService.IsElevated.Returns(false);
        var sut = CreateSut();

        var result = await sut.RunDiagnosticAsync(operation);

        result.Operation.Should().Be(operation);
        result.Success.Should().BeFalse();
        result.ElevationRequired.Should().BeTrue();
        result.ExitCode.Should().Be(-1);
        result.Output.Should().BeEmpty();
        result.Summary.Should().ContainEquivalentOf("administrator");

        await _auditLogger.Received(1).LogOperationAsync(
            "RepairEngine",
            operation.ToString(),
            Arg.Is<string>(s => s.Contains("elevation", StringComparison.OrdinalIgnoreCase)),
            "ElevationRequired",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunDiagnosticAsync_WithUnallowlistedOperation_ThrowsArgumentOutOfRangeException()
    {
        var sut = CreateSut();

        var act = async () => await sut.RunDiagnosticAsync((RepairOperation)999);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
}
