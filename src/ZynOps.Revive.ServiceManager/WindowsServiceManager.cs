using System.Management;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.ServiceManager;

public sealed class WindowsServiceManager : IServiceManager
{
    public static readonly IReadOnlySet<string> EssentialServiceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "wuauserv",
        "WinDefend",
        "mpssvc",
        "RpcSs",
        "DcomLaunch",
        "EventLog",
        "PlugPlay",
        "Dhcp",
        "Dnscache",
        "Schedule",
        "LSM",
        "Power",
        "ProfSvc",
        "SamSs",
        "BrokerInfrastructure",
        "BFE",
        "CryptSvc",
        "gpsvc",
        "nsi",
        "RpcEptMapper",
        "SecurityHealthService",
        "SystemEventsBroker",
        "TrustedInstaller",
        "UserManager",
        "Winmgmt",
        "wscsvc",
        "LanmanServer",
        "LanmanWorkstation",
        "Netman",
        "NlaSvc",
        "TimeBrokerSvc",
        "VaultSvc",
        "AudioSrv",
        "AudioEndpointBuilder",
        "CoreMessagingRegistrar",
        "StateRepository"
    };

    private readonly ILogger<WindowsServiceManager> _logger;

    public WindowsServiceManager(ILogger<WindowsServiceManager>? logger = null)
    {
        _logger = logger ?? NullLogger<WindowsServiceManager>.Instance;
    }

    public Task<IReadOnlyList<WindowsServiceInfo>> GetServicesAsync(CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<WindowsServiceInfo>>(() =>
        {
            ct.ThrowIfCancellationRequested();
            var services = new List<WindowsServiceInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DisplayName, State, StartMode, PathName, Description FROM Win32_Service");
                using var results = searcher.Get();

                foreach (ManagementBaseObject obj in results)
                {
                    using (obj)
                    {
                        ct.ThrowIfCancellationRequested();

                        string serviceName = obj["Name"]?.ToString()?.Trim() ?? string.Empty;
                        if (string.IsNullOrEmpty(serviceName))
                            continue;

                        string displayName = obj["DisplayName"]?.ToString()?.Trim() ?? serviceName;
                        string status = obj["State"]?.ToString()?.Trim() ?? "Unknown";
                        string startMode = obj["StartMode"]?.ToString()?.Trim() ?? "Unknown";
                        string executablePath = obj["PathName"]?.ToString()?.Trim() ?? string.Empty;
                        string description = obj["Description"]?.ToString()?.Trim() ?? string.Empty;

                        var category = ClassifyService(serviceName, executablePath, displayName);
                        string safetyNote = GetSafetyNote(category);

                        services.Add(new WindowsServiceInfo(
                            ServiceName: serviceName,
                            DisplayName: displayName,
                            Status: status,
                            StartMode: startMode,
                            ExecutablePath: executablePath,
                            Description: description,
                            Category: category,
                            SafetyNote: safetyNote));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to query Win32_Service via WMI.");
            }

            return services
                .OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, ct);

    public ServiceCategory ClassifyService(string serviceName, string executablePath, string displayName)
    {
        if (!string.IsNullOrWhiteSpace(serviceName) && EssentialServiceNames.Contains(serviceName.Trim()))
            return ServiceCategory.EssentialWindows;

        string path = executablePath ?? string.Empty;
        if (path.Contains(@"\System32\drivers\", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/System32/drivers/", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceCategory.Driver;
        }

        if (IsMicrosoftNonCoreService(path, displayName ?? string.Empty))
            return ServiceCategory.Optional;

        return ServiceCategory.ThirdParty;
    }

    private static bool IsMicrosoftNonCoreService(string executablePath, string displayName)
    {
        if (executablePath.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase) ||
            executablePath.Contains(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase) ||
            executablePath.Contains("svchost.exe", StringComparison.OrdinalIgnoreCase) ||
            executablePath.Contains(@"\Program Files\Microsoft", StringComparison.OrdinalIgnoreCase) ||
            executablePath.Contains(@"\Program Files (x86)\Microsoft", StringComparison.OrdinalIgnoreCase) ||
            executablePath.Contains(@"\Program Files\Windows", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (displayName.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ||
            displayName.Contains("Windows", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static string GetSafetyNote(ServiceCategory category) => category switch
    {
        ServiceCategory.EssentialWindows =>
            "Essential Windows service. Must not be disabled — disabling may cause system instability or loss of core OS functionality.",
        ServiceCategory.Driver =>
            "Kernel or hardware driver service. Do not disable unless troubleshooting a known faulty driver.",
        ServiceCategory.Optional =>
            "Non-core Microsoft/Windows service. Review usage before changing startup type.",
        ServiceCategory.ThirdParty =>
            "Third-party vendor service. Safe to review and set to Manual if unused.",
        _ => string.Empty
    };
}
