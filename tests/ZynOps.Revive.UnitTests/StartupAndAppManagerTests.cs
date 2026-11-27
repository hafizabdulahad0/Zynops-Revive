using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.StartupManager;

namespace ZynOps.Revive.UnitTests;

public sealed class StartupAndAppManagerTests
{
    [Fact]
    public void ParseCommand_SplitsQuotedPathAndArguments()
    {
        var (exe, args) = CommandMetadataHelper.ParseCommand("\"C:\\Program Files\\My App\\app.exe\" --minimized --tray");

        exe.Should().Be("C:\\Program Files\\My App\\app.exe");
        args.Should().Be("--minimized --tray");
    }

    [Fact]
    public void ParseCommand_SplitsQuotedPathWithoutArguments()
    {
        var (exe, args) = CommandMetadataHelper.ParseCommand("\"C:\\Program Files\\My App\\uninstall.exe\"");

        exe.Should().Be("C:\\Program Files\\My App\\uninstall.exe");
        args.Should().BeEmpty();
    }

    [Fact]
    public void ParseCommand_SplitsMsiExecCommand()
    {
        var (exe, args) = CommandMetadataHelper.ParseCommand("MsiExec.exe /X{12345678-1234-1234-1234-1234567890AB}");

        exe.Should().Be("MsiExec.exe");
        args.Should().Be("/X{12345678-1234-1234-1234-1234567890AB}");
    }

    [Fact]
    public void ParseCommand_ExpandsEnvironmentVariables()
    {
        var (exe, args) = CommandMetadataHelper.ParseCommand("\"%SystemRoot%\\System32\\notepad.exe\" /p");

        exe.Should().NotContain("%SystemRoot%");
        exe.Should().EndWith("System32\\notepad.exe");
        args.Should().Be("/p");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ParseCommand_HandlesNullOrWhitespace(string? command)
    {
        var (exe, args) = CommandMetadataHelper.ParseCommand(command);

        exe.Should().BeEmpty();
        args.Should().BeEmpty();
    }

    [Fact]
    public void StartupApprovedEncoding_RoundTripsEnabledAndDisabledStates()
    {
        WindowsStartupManager.IsStartupApprovedEnabled(null).Should().BeTrue();
        WindowsStartupManager.IsStartupApprovedEnabled([]).Should().BeTrue();
        WindowsStartupManager.IsStartupApprovedEnabled([0x02, 0x00, 0x00, 0x00]).Should().BeTrue();
        WindowsStartupManager.IsStartupApprovedEnabled([0x06, 0x00, 0x00, 0x00]).Should().BeTrue();
        WindowsStartupManager.IsStartupApprovedEnabled([0x03, 0x00, 0x00, 0x00]).Should().BeFalse();

        byte[] disabledBytes = WindowsStartupManager.BuildStartupApprovedValue(false);
        disabledBytes.Length.Should().Be(12);
        disabledBytes[0].Should().Be(0x03);
        WindowsStartupManager.IsStartupApprovedEnabled(disabledBytes).Should().BeFalse();

        byte[] enabledBytes = WindowsStartupManager.BuildStartupApprovedValue(true, disabledBytes);
        enabledBytes[0].Should().Be(0x02);
        WindowsStartupManager.IsStartupApprovedEnabled(enabledBytes).Should().BeTrue();
    }

    [Fact]
    public async Task GetStartupItemsAsync_ReturnsNonDestructiveInventory()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var manager = new WindowsStartupManager(auditLogger, NullLogger<WindowsStartupManager>.Instance);

        var items = await manager.GetStartupItemsAsync();

        items.Should().NotBeNull();
        foreach (var item in items)
        {
            item.Id.Should().NotBeNullOrWhiteSpace();
            item.Name.Should().NotBeNullOrWhiteSpace();
            item.Location.Should().NotBeNullOrWhiteSpace();
            item.Recommendation.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Theory]
    [InlineData("HKLM\\Run")]
    [InlineData("HKLM\\WOW6432Node\\Run")]
    [InlineData("Common Startup Folder")]
    public async Task SetStartupEnabledAsync_ReturnsClearMessage_WhenHklmRequiresElevation(string location)
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var elevation = Substitute.For<IElevationService>();
        elevation.IsElevated.Returns(false);

        var manager = new WindowsStartupManager(auditLogger, NullLogger<WindowsStartupManager>.Instance, elevation);
        var entry = new StartupEntry(
            Id: $"{location}\\TestApp",
            Name: "TestApp",
            ExecutablePath: "C:\\Program Files\\TestApp\\test.exe",
            Command: "\"C:\\Program Files\\TestApp\\test.exe\"",
            Publisher: "Test Publisher",
            SignatureStatus: "Unsigned",
            Location: location,
            IsEnabled: true,
            Recommendation: "Review");

        var (success, message) = await manager.SetStartupEnabledAsync(entry, false);

        success.Should().BeFalse();
        message.Should().Contain("administrator elevation");
        await auditLogger.Received(1).LogOperationAsync(
            "StartupManager",
            "DisableStartupItem",
            Arg.Is<string>(d => d.Contains("TestApp")),
            "RequiresElevation",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetInstalledApplicationsAsync_ReturnsNonDestructiveInventory()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var manager = new WindowsApplicationManager(auditLogger, NullLogger<WindowsApplicationManager>.Instance);

        var apps = await manager.GetInstalledApplicationsAsync();

        apps.Should().NotBeNull();
        apps.Should().NotBeEmpty("Windows systems have installed applications registered in Uninstall keys");
        apps.All(a => !string.IsNullOrWhiteSpace(a.Name)).Should().BeTrue();
    }

    [Fact]
    public async Task LaunchUninstallerAsync_ReturnsFailure_WhenUninstallCommandIsEmpty()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var manager = new WindowsApplicationManager(auditLogger, NullLogger<WindowsApplicationManager>.Instance);
        var app = new InstalledApplication("Sample App", "1.0.0", "Sample Corp", "", "", 0, "");

        var (success, message) = await manager.LaunchUninstallerAsync(app);

        success.Should().BeFalse();
        message.Should().Contain("No official uninstall command");
        await auditLogger.Received(1).LogOperationAsync(
            "ApplicationManager",
            "LaunchUninstaller",
            Arg.Is<string>(d => d.Contains("Sample App")),
            "NoCommand",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LaunchUninstallerAsync_ReturnsFailure_WhenExecutableDoesNotExist()
    {
        var auditLogger = Substitute.For<IAuditLogger>();
        var manager = new WindowsApplicationManager(auditLogger, NullLogger<WindowsApplicationManager>.Instance);
        var app = new InstalledApplication(
            "Missing Uninstaller App",
            "1.0.0",
            "Sample Corp",
            "",
            "",
            0,
            "\"C:\\NonExistentFolder_ZynOpsTest\\uninstall.exe\" /S");

        var (success, message) = await manager.LaunchUninstallerAsync(app);

        success.Should().BeFalse();
        message.Should().Contain("not found");
        await auditLogger.Received(1).LogOperationAsync(
            "ApplicationManager",
            "LaunchUninstaller",
            Arg.Is<string>(d => d.Contains("Missing Uninstaller App")),
            "NotFound",
            Arg.Any<CancellationToken>());
    }
}
