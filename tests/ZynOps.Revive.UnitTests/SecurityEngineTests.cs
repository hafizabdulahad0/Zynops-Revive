using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.SecurityEngine;

namespace ZynOps.Revive.UnitTests;

public sealed class SecurityEngineTests
{
    [Fact]
    public async Task InvestigateFileAsync_ComputesSha256AndMetadata_ForExistingTempFile()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"zynops-sec-test-{Guid.NewGuid():N}.txt");
        byte[] content = Encoding.UTF8.GetBytes("ZynOps.Revive Phase 6 Security Test Payload");
        string expectedHash = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        try
        {
            await File.WriteAllBytesAsync(tempFile, content);

            var auditLogger = Substitute.For<IAuditLogger>();
            var engine = new WindowsSecurityEngine(auditLogger, NullLogger<WindowsSecurityEngine>.Instance);

            var result = await engine.InvestigateFileAsync(tempFile);

            result.Exists.Should().BeTrue();
            result.FilePath.Should().Be(Path.GetFullPath(tempFile));
            result.SizeBytes.Should().Be(content.Length);
            result.Sha256Hash.Should().Be(expectedHash);
            result.SignatureStatus.Should().Be("Unsigned");
            result.AssessmentNote.Should().Contain("not a malware verdict");
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task InvestigateFileAsync_ReturnsNotFound_WhenFileDoesNotExist()
    {
        string missingFile = Path.Combine(Path.GetTempPath(), $"zynops-missing-{Guid.NewGuid():N}.bin");
        var auditLogger = Substitute.For<IAuditLogger>();
        var engine = new WindowsSecurityEngine(auditLogger, NullLogger<WindowsSecurityEngine>.Instance);

        var result = await engine.InvestigateFileAsync(missingFile);

        result.Exists.Should().BeFalse();
        result.SizeBytes.Should().Be(0);
        result.Sha256Hash.Should().BeEmpty();
        result.SignatureStatus.Should().Be("NotFound");
        result.AssessmentNote.Should().Contain("does not exist");
    }

    [Fact]
    public async Task GetDefenderStatusAsync_HandlesQueryGracefullyWithoutThrowing()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var engine = new WindowsSecurityEngine(auditLogger, NullLogger<WindowsSecurityEngine>.Instance);

        var status = await engine.GetDefenderStatusAsync();

        status.Should().NotBeNull();
        status.StatusSummary.Should().NotBeNullOrWhiteSpace();
        status.SignatureVersion.Should().NotBeNullOrWhiteSpace();
    }
}
