namespace ZynOps.Revive.Core.Models;

public enum ServiceCategory
{
    EssentialWindows,
    Driver,
    ThirdParty,
    Optional
}

public sealed record WindowsServiceInfo(
    string ServiceName,
    string DisplayName,
    string Status,
    string StartMode,
    string ExecutablePath,
    string Description,
    ServiceCategory Category,
    string SafetyNote);
