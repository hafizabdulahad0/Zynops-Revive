using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.ServiceManager;

namespace ZynOps.Revive.UnitTests;

public sealed class ServiceManagerTests
{
    private readonly WindowsServiceManager _sut = new(NullLogger<WindowsServiceManager>.Instance);

    [Theory]
    [InlineData("wuauserv", @"C:\WINDOWS\system32\svchost.exe -k netsvcs -p", "Windows Update")]
    [InlineData("WinDefend", @"""C:\ProgramData\Microsoft\Windows Defender\Platform\MsMpEng.exe""", "Microsoft Defender Antivirus Service")]
    [InlineData("mpssvc", @"C:\WINDOWS\system32\svchost.exe -k LocalServiceNoNetworkFirewall -p", "Windows Defender Firewall")]
    [InlineData("RpcSs", @"C:\WINDOWS\system32\svchost.exe -k rpcss -p", "Remote Procedure Call (RPC)")]
    [InlineData("DcomLaunch", @"C:\WINDOWS\system32\svchost.exe -k DcomLaunch -p", "DCOM Server Process Launcher")]
    [InlineData("EventLog", @"C:\WINDOWS\System32\svchost.exe -k LocalServiceNetworkRestricted -p", "Windows Event Log")]
    [InlineData("PlugPlay", @"C:\WINDOWS\system32\svchost.exe -k DcomLaunch -p", "Plug and Play")]
    [InlineData("Dhcp", @"C:\WINDOWS\system32\svchost.exe -k LocalServiceNetworkRestricted -p", "DHCP Client")]
    [InlineData("Dnscache", @"C:\WINDOWS\system32\svchost.exe -k NetworkService -p", "DNS Client")]
    [InlineData("Schedule", @"C:\WINDOWS\system32\svchost.exe -k netsvcs -p", "Task Scheduler")]
    [InlineData("LSM", @"C:\WINDOWS\system32\svchost.exe -k DcomLaunch -p", "Local Session Manager")]
    [InlineData("Power", @"C:\WINDOWS\system32\svchost.exe -k DcomLaunch -p", "Power")]
    [InlineData("ProfSvc", @"C:\WINDOWS\system32\svchost.exe -k netsvcs -p", "User Profile Service")]
    [InlineData("SamSs", @"C:\WINDOWS\system32\lsass.exe", "Security Accounts Manager")]
    [InlineData("BrokerInfrastructure", @"C:\WINDOWS\system32\svchost.exe -k DcomLaunch -p", "Background Tasks Infrastructure Service")]
    [InlineData("WUAUSERV", @"C:\WINDOWS\system32\svchost.exe -k netsvcs", "Windows Update")]
    public void ClassifyService_ReturnsEssentialWindows_ForEssentialServices(
        string serviceName, string executablePath, string displayName)
    {
        var category = _sut.ClassifyService(serviceName, executablePath, displayName);

        category.Should().Be(ServiceCategory.EssentialWindows);
    }

    [Theory]
    [InlineData("AmdK8", @"C:\WINDOWS\System32\drivers\amdk8.sys", "AMD K8 Processor Driver")]
    [InlineData("nvlddmkm", @"\SystemRoot\System32\drivers\nvlddmkm.sys", "NVIDIA Display Driver")]
    [InlineData("VBoxGuest", @"C:\Windows\system32\drivers\VBoxGuest.sys", "VirtualBox Guest Additions")]
    public void ClassifyService_ReturnsDriver_ForDriverServices(
        string serviceName, string executablePath, string displayName)
    {
        var category = _sut.ClassifyService(serviceName, executablePath, displayName);

        category.Should().Be(ServiceCategory.Driver);
    }

    [Theory]
    [InlineData("Steam Client Service", @"""C:\Program Files (x86)\Common Files\Steam\SteamService.exe""", "Steam Client Service")]
    [InlineData("AdobeUpdateService", @"""C:\Program Files (x86)\Common Files\Adobe\OOBE\PDApp\UWA\updater.exe""", "Adobe Update Service")]
    [InlineData("DockerDesktopService", @"""C:\Program Files\Docker\Docker\com.docker.service""", "Docker Desktop Service")]
    public void ClassifyService_ReturnsThirdParty_ForExternalVendorServices(
        string serviceName, string executablePath, string displayName)
    {
        var category = _sut.ClassifyService(serviceName, executablePath, displayName);

        category.Should().Be(ServiceCategory.ThirdParty);
    }

    [Theory]
    [InlineData("WSearch", @"C:\WINDOWS\system32\SearchIndexer.exe /Embedding", "Windows Search")]
    [InlineData("edgeupdate", @"""C:\Program Files (x86)\Microsoft\EdgeUpdate\MicrosoftEdgeUpdate.exe"" /svc", "Microsoft Edge Update Service")]
    public void ClassifyService_ReturnsOptional_ForNonCoreMicrosoftServices(
        string serviceName, string executablePath, string displayName)
    {
        var category = _sut.ClassifyService(serviceName, executablePath, displayName);

        category.Should().Be(ServiceCategory.Optional);
    }

    [Fact]
    public async Task GetServicesAsync_ReturnsServicesWithEssentialSafetyNotes()
    {
        var services = await _sut.GetServicesAsync();

        services.Should().NotBeEmpty();
        var essential = services.Where(s => s.Category == ServiceCategory.EssentialWindows).ToList();
        essential.Should().NotBeEmpty();
        essential.Should().AllSatisfy(s => s.SafetyNote.Should().Contain("Must not be disabled"));
    }
}
