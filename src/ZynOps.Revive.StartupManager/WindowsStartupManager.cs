using System.Security.Principal;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.StartupManager;

public sealed class WindowsStartupManager : IStartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOnceKeyPath = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string StartupApprovedBasePath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsStartupManager> _logger;
    private readonly IElevationService? _elevationService;

    public WindowsStartupManager(
        IAuditLogger auditLogger,
        ILogger<WindowsStartupManager> logger,
        IElevationService? elevationService = null)
    {
        _auditLogger = auditLogger;
        _logger = logger;
        _elevationService = elevationService;
    }

    public Task<IReadOnlyList<StartupEntry>> GetStartupItemsAsync(CancellationToken ct = default) => Task.Run<IReadOnlyList<StartupEntry>>(() =>
    {
        ct.ThrowIfCancellationRequested();

        var results = new List<StartupEntry>();

        ReadRegistryRunKey(RegistryHive.CurrentUser, RegistryView.Default, RunKeyPath, "HKCU\\Run", "Run", results, ct);
        ReadRegistryRunKey(RegistryHive.CurrentUser, RegistryView.Default, RunOnceKeyPath, "HKCU\\RunOnce", "Run", results, ct);

        ReadRegistryRunKey(RegistryHive.LocalMachine, RegistryView.Registry64, RunKeyPath, "HKLM\\Run", "Run", results, ct);
        ReadRegistryRunKey(RegistryHive.LocalMachine, RegistryView.Registry64, RunOnceKeyPath, "HKLM\\RunOnce", "Run", results, ct);

        if (Environment.Is64BitOperatingSystem)
        {
            ReadRegistryRunKey(RegistryHive.LocalMachine, RegistryView.Registry32, RunKeyPath, "HKLM\\WOW6432Node\\Run", "Run32", results, ct);
        }

        ReadStartupFolder(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            "User Startup Folder",
            RegistryHive.CurrentUser,
            results,
            ct);

        ReadStartupFolder(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            "Common Startup Folder",
            RegistryHive.LocalMachine,
            results,
            ct);

        return results
            .OrderBy(item => item.Location, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }, ct);

    public async Task<(bool Success, string Message)> SetStartupEnabledAsync(StartupEntry entry, bool enabled, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (entry is null || string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.Location))
        {
            return (false, "Invalid startup entry.");
        }

        string operation = enabled ? "EnableStartupItem" : "DisableStartupItem";
        string details = $"Id={entry.Id}; Location={entry.Location}; Name={entry.Name}";

        bool isMachineWide = entry.Location.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) ||
                             entry.Location.Equals("Common Startup Folder", StringComparison.OrdinalIgnoreCase);

        if (isMachineWide && !IsElevated())
        {
            string msg = $"Modifying machine-wide startup item '{entry.Name}' ({entry.Location}) requires administrator elevation. Please restart ZynOps Revive as Administrator.";
            await _auditLogger.LogOperationAsync("StartupManager", operation, details, "RequiresElevation", ct);
            _logger.LogWarning("Blocked non-elevated startup toggle for machine-wide item {Id}", entry.Id);
            return (false, msg);
        }

        var (hive, view, approvedSubKeyName) = ResolveApprovedTarget(entry.Location);
        if (approvedSubKeyName is null)
        {
            string msg = $"Unsupported startup location '{entry.Location}'.";
            await _auditLogger.LogOperationAsync("StartupManager", operation, details, "UnsupportedLocation", ct);
            return (false, msg);
        }

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var approvedKey = baseKey.CreateSubKey($@"{StartupApprovedBasePath}\{approvedSubKeyName}", writable: true);
            if (approvedKey is null)
            {
                string msg = $"Unable to open StartupApproved registry key for '{entry.Location}'.";
                await _auditLogger.LogOperationAsync("StartupManager", operation, details, "Failed", ct);
                return (false, msg);
            }

            var existing = approvedKey.GetValue(entry.Name) as byte[];
            byte[] updated = BuildStartupApprovedValue(enabled, existing);
            approvedKey.SetValue(entry.Name, updated, RegistryValueKind.Binary);

            string msgSuccess = $"Startup item '{entry.Name}' has been {(enabled ? "enabled" : "disabled")}.";
            await _auditLogger.LogOperationAsync("StartupManager", operation, details, "Success", ct);
            _logger.LogInformation("Updated StartupApproved state for {Id} to {State}", entry.Id, enabled ? "Enabled" : "Disabled");
            return (true, msgSuccess);
        }
        catch (UnauthorizedAccessException ex)
        {
            string msg = $"Access denied updating '{entry.Name}' ({entry.Location}): {ex.Message}";
            await _auditLogger.LogOperationAsync("StartupManager", operation, $"{details}; Error={ex.Message}", "AccessDenied", ct);
            _logger.LogWarning(ex, "Access denied toggling startup item {Id}", entry.Id);
            return (false, msg);
        }
        catch (Exception ex)
        {
            string msg = $"Failed to update startup item '{entry.Name}': {ex.Message}";
            await _auditLogger.LogOperationAsync("StartupManager", operation, $"{details}; Error={ex.Message}", "Failed", ct);
            _logger.LogWarning(ex, "Failed toggling startup item {Id}", entry.Id);
            return (false, msg);
        }
    }

    public static bool IsStartupApprovedEnabled(byte[]? rawValue)
    {
        if (rawValue is null || rawValue.Length == 0)
            return true;

        // Windows StartupApproved uses even first byte (0x02 / 0x06) for Enabled and odd (0x03 / 0x01) for Disabled.
        return (rawValue[0] & 0x01) == 0;
    }

    public static byte[] BuildStartupApprovedValue(bool enabled, byte[]? existing = null)
    {
        byte[] buffer = new byte[12];
        if (existing is not null && existing.Length > 0)
        {
            Array.Copy(existing, buffer, Math.Min(existing.Length, buffer.Length));
        }

        buffer[0] = enabled ? (byte)0x02 : (byte)0x03;
        if (enabled)
        {
            Array.Clear(buffer, 4, 8);
        }
        else
        {
            BitConverter.TryWriteBytes(buffer.AsSpan(4, 8), DateTime.UtcNow.ToFileTimeUtc());
        }

        return buffer;
    }

    private void ReadRegistryRunKey(
        RegistryHive hive,
        RegistryView view,
        string subKeyPath,
        string locationLabel,
        string approvedSubKeyName,
        List<StartupEntry> results,
        CancellationToken ct)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var runKey = baseKey.OpenSubKey(subKeyPath, writable: false);
            if (runKey is null)
                return;

            var approvedMap = ReadStartupApprovedMap(baseKey, approvedSubKeyName);

            foreach (string valueName in runKey.GetValueNames())
            {
                ct.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(valueName))
                    continue;

                string command = runKey.GetValue(valueName)?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(command))
                    continue;

                var (executablePath, _) = CommandMetadataHelper.ParseCommand(command);
                string publisher = CommandMetadataHelper.TryGetPublisher(executablePath);
                string signatureStatus = CommandMetadataHelper.TryGetSignatureStatus(executablePath);
                bool isEnabled = !approvedMap.TryGetValue(valueName, out var rawApproved) || IsStartupApprovedEnabled(rawApproved);

                results.Add(new StartupEntry(
                    Id: $"{locationLabel}\\{valueName}",
                    Name: valueName,
                    ExecutablePath: executablePath,
                    Command: command,
                    Publisher: publisher,
                    SignatureStatus: signatureStatus,
                    Location: locationLabel,
                    IsEnabled: isEnabled,
                    Recommendation: BuildRecommendation(publisher, signatureStatus)));
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed reading startup registry key {Location}", locationLabel);
        }
    }

    private void ReadStartupFolder(
        string folderPath,
        string locationLabel,
        RegistryHive approvedHive,
        List<StartupEntry> results,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(approvedHive, RegistryView.Default);
            var approvedMap = ReadStartupApprovedMap(baseKey, "StartupFolder");

            foreach (string filePath in Directory.EnumerateFiles(folderPath))
            {
                ct.ThrowIfCancellationRequested();

                string fileName = Path.GetFileName(filePath);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    continue;

                string displayName = Path.GetFileNameWithoutExtension(fileName);
                string publisher = CommandMetadataHelper.TryGetPublisher(filePath);
                string signatureStatus = CommandMetadataHelper.TryGetSignatureStatus(filePath);
                bool isEnabled = !approvedMap.TryGetValue(fileName, out var rawApproved) || IsStartupApprovedEnabled(rawApproved);

                results.Add(new StartupEntry(
                    Id: $"{locationLabel}\\{fileName}",
                    Name: fileName,
                    ExecutablePath: filePath,
                    Command: filePath,
                    Publisher: publisher,
                    SignatureStatus: signatureStatus,
                    Location: locationLabel,
                    IsEnabled: isEnabled,
                    Recommendation: BuildRecommendation(publisher, signatureStatus)));
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed reading startup folder {FolderPath}", folderPath);
        }
    }

    private static Dictionary<string, byte[]> ReadStartupApprovedMap(RegistryKey baseKey, string approvedSubKeyName)
    {
        var map = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var approvedKey = baseKey.OpenSubKey($@"{StartupApprovedBasePath}\{approvedSubKeyName}", writable: false);
            if (approvedKey is null)
                return map;

            foreach (string name in approvedKey.GetValueNames())
            {
                if (approvedKey.GetValue(name) is byte[] bytes)
                {
                    map[name] = bytes;
                }
            }
        }
        catch
        {
            // StartupApproved key may not exist yet on clean systems.
        }

        return map;
    }

    private static (RegistryHive Hive, RegistryView View, string? ApprovedSubKey) ResolveApprovedTarget(string location) =>
        location switch
        {
            "HKCU\\Run" or "HKCU\\RunOnce" => (RegistryHive.CurrentUser, RegistryView.Default, "Run"),
            "User Startup Folder" => (RegistryHive.CurrentUser, RegistryView.Default, "StartupFolder"),
            "HKLM\\Run" or "HKLM\\RunOnce" => (RegistryHive.LocalMachine, RegistryView.Registry64, "Run"),
            "HKLM\\WOW6432Node\\Run" => (RegistryHive.LocalMachine, RegistryView.Registry32, "Run32"),
            "Common Startup Folder" => (RegistryHive.LocalMachine, RegistryView.Default, "StartupFolder"),
            _ => (RegistryHive.CurrentUser, RegistryView.Default, null)
        };

    private static string BuildRecommendation(string publisher, string signatureStatus)
    {
        if (signatureStatus is "Unsigned" or "Signed (Unverified)")
            return "Review: Unsigned or unverified startup item";

        if (publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) && signatureStatus == "Signed (Valid)")
            return "Keep: Signed Microsoft component";

        if (signatureStatus == "Signed (Valid)")
            return "Optional: Signed third-party startup item";

        return "Review: Startup item";
    }

    private bool IsElevated()
    {
        if (_elevationService is not null)
            return _elevationService.IsElevated;

        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
