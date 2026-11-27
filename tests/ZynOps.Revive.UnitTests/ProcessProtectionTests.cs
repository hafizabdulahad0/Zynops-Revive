using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.ProcessManager;

namespace ZynOps.Revive.UnitTests;

public sealed class ProcessProtectionTests
{
    [Theory]
    [InlineData("Idle")]
    [InlineData("System")]
    [InlineData("Registry")]
    [InlineData("smss")]
    [InlineData("csrss")]
    [InlineData("wininit")]
    [InlineData("services")]
    [InlineData("lsass")]
    [InlineData("svchost")]
    [InlineData("winlogon")]
    [InlineData("dwm")]
    [InlineData("fontdrvhost")]
    [InlineData("Memory Compression")]
    [InlineData("SVCHOST")]
    [InlineData("lsass.exe")]
    public void IsProtectedSystemProcess_ReturnsTrue_ForProtectedProcesses(string processName)
    {
        WindowsProcessAnalyzer.IsProtectedSystemProcess(processName).Should().BeTrue();
    }

    [Theory]
    [InlineData("notepad")]
    [InlineData("chrome")]
    [InlineData("Code")]
    [InlineData("")]
    [InlineData(null)]
    public void IsProtectedSystemProcess_ReturnsFalse_ForNonProtectedProcesses(string? processName)
    {
        WindowsProcessAnalyzer.IsProtectedSystemProcess(processName).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task TryTerminateProcessAsync_RefusesSystemAndIdlePids_AndLogsAudit(int protectedPid)
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var analyzer = new WindowsProcessAnalyzer(auditLogger, NullLogger<WindowsProcessAnalyzer>.Instance);

        var (success, message) = await analyzer.TryTerminateProcessAsync(protectedPid);

        success.Should().BeFalse();
        message.Should().Contain("Refused");
        await auditLogger.Received(1).LogOperationAsync(
            "ProcessManager",
            "TerminateProcess",
            Arg.Is<string>(d => d.Contains($"PID={protectedPid}")),
            "Refused",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TryTerminateProcessAsync_RefusesProtectedRunningProcess_AndLogsAudit()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var analyzer = new WindowsProcessAnalyzer(auditLogger, NullLogger<WindowsProcessAnalyzer>.Instance);

        var processes = await analyzer.GetRunningProcessesAsync();
        var protectedProc = processes.FirstOrDefault(p => p.IsProtectedSystemProcess && p.Pid > 4);
        protectedProc.Should().NotBeNull("Windows always runs protected system processes such as svchost or csrss");

        var (success, message) = await analyzer.TryTerminateProcessAsync(protectedProc!.Pid);

        success.Should().BeFalse();
        message.Should().Contain("Refused");
        await auditLogger.Received(1).LogOperationAsync(
            "ProcessManager",
            "TerminateProcess",
            Arg.Is<string>(d => d.Contains($"PID={protectedProc.Pid}")),
            "Refused",
            Arg.Any<CancellationToken>());
    }
}
