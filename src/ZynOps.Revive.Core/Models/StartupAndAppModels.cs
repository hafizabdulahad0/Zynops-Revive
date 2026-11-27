namespace ZynOps.Revive.Core.Models;

public sealed record StartupEntry(
    string Id,
    string Name,
    string ExecutablePath,
    string Command,
    string Publisher,
    string SignatureStatus,
    string Location,
    bool IsEnabled,
    string Recommendation);

public sealed record InstalledApplication(
    string Name,
    string Version,
    string Publisher,
    string InstallLocation,
    string InstallDate,
    long EstimatedSizeBytes,
    string UninstallCommand);
