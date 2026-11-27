using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.StartupManager;

public sealed class WindowsApplicationManager : IApplicationManager
{
    private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsApplicationManager> _logger;

    public WindowsApplicationManager(IAuditLogger auditLogger, ILogger<WindowsApplicationManager> logger)
    {
        _auditLogger = auditLogger;
        _logger = logger;
    }

    public Task<IReadOnlyList<InstalledApplication>> GetInstalledApplicationsAsync(CancellationToken ct = default) => Task.Run<IReadOnlyList<InstalledApplication>>(() =>
    {
        ct.ThrowIfCancellationRequested();

        var apps = new List<InstalledApplication>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ReadUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry64, apps, seen, ct);
        if (Environment.Is64BitOperatingSystem)
        {
            ReadUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry32, apps, seen, ct);
        }
        ReadUninstallHive(RegistryHive.CurrentUser, RegistryView.Default, apps, seen, ct);

        return apps
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }, ct);

    public async Task<(bool Success, string Message)> LaunchUninstallerAsync(InstalledApplication app, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (app is null || string.IsNullOrWhiteSpace(app.UninstallCommand))
        {
            string msg = "No official uninstall command is registered for this application.";
            await _auditLogger.LogOperationAsync("ApplicationManager", "LaunchUninstaller", $"Name={app?.Name ?? "Unknown"}", "NoCommand", ct);
            return (false, msg);
        }

        var (executablePath, arguments) = CommandMetadataHelper.ParseCommand(app.UninstallCommand);
        string resolvedExe = ResolveExecutablePath(executablePath);

        if (string.IsNullOrWhiteSpace(resolvedExe) || !CommandMetadataHelper.TryFileExists(resolvedExe))
        {
            string msg = $"Uninstaller executable was not found: '{executablePath}'.";
            await _auditLogger.LogOperationAsync("ApplicationManager", "LaunchUninstaller", $"Name={app.Name}; Executable={executablePath}", "NotFound", ct);
            _logger.LogWarning("Uninstaller executable not found for {AppName}: {Exe}", app.Name, executablePath);
            return (false, msg);
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = resolvedExe,
                Arguments = arguments,
                UseShellExecute = false
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                string msg = $"Failed to start uninstaller for '{app.Name}'.";
                await _auditLogger.LogOperationAsync("ApplicationManager", "LaunchUninstaller", $"Name={app.Name}; Executable={resolvedExe}", "Failed", ct);
                return (false, msg);
            }

            string successMsg = $"Launched uninstaller for '{app.Name}'.";
            await _auditLogger.LogOperationAsync("ApplicationManager", "LaunchUninstaller", $"Name={app.Name}; Executable={resolvedExe}", "Success", ct);
            _logger.LogInformation("Launched uninstaller for {AppName} ({Exe})", app.Name, resolvedExe);
            return (true, successMsg);
        }
        catch (Exception ex)
        {
            string msg = $"Failed to launch uninstaller for '{app.Name}': {ex.Message}";
            await _auditLogger.LogOperationAsync("ApplicationManager", "LaunchUninstaller", $"Name={app.Name}; Executable={resolvedExe}; Error={ex.Message}", "Failed", ct);
            _logger.LogWarning(ex, "Failed to launch uninstaller for {AppName}", app.Name);
            return (false, msg);
        }
    }

    internal static string ResolveExecutablePath(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return string.Empty;

        string trimmed = executablePath.Trim();
        if (trimmed.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        }

        return trimmed;
    }

    private void ReadUninstallHive(
        RegistryHive hive,
        RegistryView view,
        List<InstalledApplication> apps,
        HashSet<string> seen,
        CancellationToken ct)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstallKey = baseKey.OpenSubKey(UninstallKeyPath, writable: false);
            if (uninstallKey is null)
                return;

            foreach (string subKeyName in uninstallKey.GetSubKeyNames())
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    using var appKey = uninstallKey.OpenSubKey(subKeyName, writable: false);
                    if (appKey is null)
                        continue;

                    if (appKey.GetValue("SystemComponent") is int sysComp && sysComp == 1)
                        continue;

                    if (!string.IsNullOrWhiteSpace(appKey.GetValue("ParentKeyName")?.ToString()))
                        continue;

                    string displayName = appKey.GetValue("DisplayName")?.ToString()?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(displayName))
                        continue;

                    string version = appKey.GetValue("DisplayVersion")?.ToString()?.Trim() ?? string.Empty;
                    string publisher = appKey.GetValue("Publisher")?.ToString()?.Trim() ?? "Unknown";
                    string installLocation = appKey.GetValue("InstallLocation")?.ToString()?.Trim() ?? string.Empty;
                    string installDate = FormatInstallDate(appKey.GetValue("InstallDate")?.ToString()?.Trim());
                    long estimatedSizeBytes = ReadEstimatedSizeBytes(appKey.GetValue("EstimatedSize"));
                    string uninstallCommand = appKey.GetValue("UninstallString")?.ToString()?.Trim()
                        ?? appKey.GetValue("QuietUninstallString")?.ToString()?.Trim()
                        ?? string.Empty;

                    string dedupeKey = $"{displayName}|{version}|{publisher}";
                    if (!seen.Add(dedupeKey))
                        continue;

                    apps.Add(new InstalledApplication(
                        Name: displayName,
                        Version: version,
                        Publisher: publisher,
                        InstallLocation: installLocation,
                        InstallDate: installDate,
                        EstimatedSizeBytes: estimatedSizeBytes,
                        UninstallCommand: uninstallCommand));
                }
                catch
                {
                    // Skip inaccessible individual subkeys.
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed reading uninstall registry hive {Hive} ({View})", hive, view);
        }
    }

    private static long ReadEstimatedSizeBytes(object? rawValue)
    {
        if (rawValue is int kbInt && kbInt > 0)
            return kbInt * 1024L;

        if (rawValue is long kbLong && kbLong > 0)
            return kbLong * 1024L;

        return 0L;
    }

    private static string FormatInstallDate(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
            return string.Empty;

        if (rawDate.Length == 8 &&
            int.TryParse(rawDate[..4], out _) &&
            int.TryParse(rawDate[4..6], out _) &&
            int.TryParse(rawDate[6..8], out _))
        {
            return $"{rawDate[..4]}-{rawDate[4..6]}-{rawDate[6..8]}";
        }

        return rawDate;
    }
}
