using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.CleanupEngine;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.UnitTests;

public sealed class CleanupSafetyTests : IDisposable
{
    private readonly string _testRoot;

    public CleanupSafetyTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), $"ZynOps_Revive_CleanupTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testRoot))
                Directory.Delete(_testRoot, recursive: true);
        }
        catch
        {
            // Best-effort cleanup of isolated test folder.
        }
    }

    private static WindowsCleanupEngine CreateEngine(IAuditLogger? auditLogger = null)
    {
        auditLogger ??= Substitute.For<IAuditLogger>();
        return new WindowsCleanupEngine(auditLogger, NullLogger<WindowsCleanupEngine>.Instance);
    }

    [Theory]
    [InlineData(@"C:\Windows\WinSxS\amd64_test\file.dll")]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\driver.inf")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Windows\SysWOW64\notepad.exe")]
    [InlineData(@"C:\Users\TestUser\Documents\report.docx")]
    [InlineData(@"C:\Users\TestUser\Desktop\notes.txt")]
    [InlineData(@"C:\Users\TestUser\.ssh\id_rsa")]
    [InlineData(@"C:\Users\TestUser\repo\.git\config")]
    [InlineData(@"..\..\Windows\System32\cmd.exe")]
    [InlineData("")]
    [InlineData("   ")]
    public void IsProtectedPath_ReturnsTrue_ForProtectedAndOutOfScopePaths(string path)
    {
        var engine = CreateEngine();

        engine.IsProtectedPath(path).Should().BeTrue();
    }

    [Fact]
    public void IsProtectedPath_ReturnsTrue_ForPathTraversalOutOfTemp()
    {
        var engine = CreateEngine();
        var traversalPath = Path.Combine(Path.GetTempPath(), "..", "..", "Documents", "secret.txt");

        engine.IsProtectedPath(traversalPath).Should().BeTrue();
    }

    [Fact]
    public void IsProtectedPath_ReturnsTrue_ForHardBlockedSubfolderInsideTemp()
    {
        var engine = CreateEngine();
        var sneakySshInTemp = Path.Combine(_testRoot, ".ssh", "id_ed25519");

        engine.IsProtectedPath(sneakySshInTemp).Should().BeTrue();
    }

    [Fact]
    public void IsProtectedPath_ReturnsFalse_ForFileInsideTempSubfolder()
    {
        var engine = CreateEngine();
        var safeTempFile = Path.Combine(_testRoot, "stale_cache.tmp");

        engine.IsProtectedPath(safeTempFile).Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteCleanupAsync_DeletesApprovedTempFiles_AndLeavesOtherFilesUntouched()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var engine = CreateEngine(auditLogger);

        var targetFile = Path.Combine(_testRoot, "junk.tmp");
        var untouchedFile = Path.Combine(_testRoot, "keep.tmp");
        await File.WriteAllTextAsync(targetFile, "junk-data");
        await File.WriteAllTextAsync(untouchedFile, "keep-data");

        var candidates = new[]
        {
            new CleanupCandidate(
                FilePath: targetFile,
                DirectoryPath: _testRoot,
                Category: "User Temp",
                SizeBytes: new FileInfo(targetFile).Length,
                Risk: CleanupRiskLevel.Safe,
                LastModified: DateTimeOffset.UtcNow.AddHours(-2),
                IsSelected: true),
            new CleanupCandidate(
                FilePath: untouchedFile,
                DirectoryPath: _testRoot,
                Category: "User Temp",
                SizeBytes: new FileInfo(untouchedFile).Length,
                Risk: CleanupRiskLevel.Safe,
                LastModified: DateTimeOffset.UtcNow.AddHours(-2),
                IsSelected: false)
        };

        var result = await engine.ExecuteCleanupAsync(candidates);

        result.FilesRemoved.Should().Be(1);
        result.FilesFailedOrInUse.Should().Be(0);
        result.BytesRecovered.Should().BeGreaterThan(0);
        result.Errors.Should().BeEmpty();
        File.Exists(targetFile).Should().BeFalse();
        File.Exists(untouchedFile).Should().BeTrue();

        await auditLogger.Received(1).LogOperationAsync(
            "CleanupEngine",
            "ExecuteCleanup",
            Arg.Is<string>(d => d.Contains("Removed=1")),
            "Success",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteCleanupAsync_HandlesLockedAndMissingFilesGracefully()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var engine = CreateEngine(auditLogger);

        var lockedFile = Path.Combine(_testRoot, "locked.tmp");
        var missingFile = Path.Combine(_testRoot, "missing.tmp");
        await File.WriteAllTextAsync(lockedFile, "locked-content");

        await using var lockStream = new FileStream(
            lockedFile,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None);

        var candidates = new[]
        {
            new CleanupCandidate(
                FilePath: lockedFile,
                DirectoryPath: _testRoot,
                Category: "User Temp",
                SizeBytes: 14,
                Risk: CleanupRiskLevel.Safe,
                LastModified: DateTimeOffset.UtcNow.AddHours(-3),
                IsSelected: true),
            new CleanupCandidate(
                FilePath: missingFile,
                DirectoryPath: _testRoot,
                Category: "User Temp",
                SizeBytes: 100,
                Risk: CleanupRiskLevel.Safe,
                LastModified: DateTimeOffset.UtcNow.AddHours(-3),
                IsSelected: true)
        };

        var result = await engine.ExecuteCleanupAsync(candidates);

        result.FilesRemoved.Should().Be(0);
        result.FilesFailedOrInUse.Should().Be(2);
        result.BytesRecovered.Should().Be(0);
        result.Errors.Should().HaveCount(2);
        File.Exists(lockedFile).Should().BeTrue();
    }
}
