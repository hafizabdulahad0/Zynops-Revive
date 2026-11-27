using System.Security;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.CleanupEngine;

public sealed class WindowsCleanupEngine : ICleanupEngine
{
    private static readonly TimeSpan RecentTempFileThreshold = TimeSpan.FromHours(1);

    private static readonly IReadOnlySet<string> HardBlockedSegments = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "WinSxS",
        "DriverStore",
        "System32",
        "SysWOW64",
        "Documents",
        "Desktop",
        "Pictures",
        "Videos",
        "Music",
        ".git",
        ".ssh"
    };

    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsCleanupEngine> _logger;
    private readonly IReadOnlyList<ScanTarget> _scanTargets;
    private readonly IReadOnlyList<string> _allowedRootsWithTrailingSlash;

    public WindowsCleanupEngine(IAuditLogger auditLogger, ILogger<WindowsCleanupEngine> logger)
    {
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _scanTargets = BuildScanTargets();
        _allowedRootsWithTrailingSlash = _scanTargets
            .Select(t => EnsureTrailingSeparator(t.NormalizedPath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public Task<IReadOnlyList<CleanupCandidate>> IdentifyJunkAsync(CancellationToken ct = default)
    {
        return Task.Run<IReadOnlyList<CleanupCandidate>>(() =>
        {
            var candidates = new List<CleanupCandidate>();
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cutoffUtc = DateTimeOffset.UtcNow - RecentTempFileThreshold;

            var enumerationOptions = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
            };

            foreach (var target in _scanTargets)
            {
                ct.ThrowIfCancellationRequested();

                if (!Directory.Exists(target.NormalizedPath))
                    continue;

                try
                {
                    foreach (var filePath in Directory.EnumerateFiles(target.NormalizedPath, "*", enumerationOptions))
                    {
                        ct.ThrowIfCancellationRequested();

                        if (IsProtectedPath(filePath))
                            continue;

                        string normalizedFilePath;
                        try
                        {
                            normalizedFilePath = Path.GetFullPath(filePath);
                        }
                        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
                        {
                            continue;
                        }

                        if (!seenFiles.Add(normalizedFilePath))
                            continue;

                        try
                        {
                            var info = new FileInfo(normalizedFilePath);
                            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                                continue;

                            var lastModified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
                            if (target.SkipRecentlyModified && lastModified > cutoffUtc)
                                continue;

                            candidates.Add(new CleanupCandidate(
                                FilePath: normalizedFilePath,
                                DirectoryPath: info.DirectoryName ?? target.NormalizedPath,
                                Category: target.Category,
                                SizeBytes: info.Length,
                                Risk: target.Risk,
                                LastModified: lastModified,
                                IsSelected: true));
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                        {
                            _logger.LogDebug(ex, "Skipping inaccessible file during junk scan: {FilePath}", normalizedFilePath);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    _logger.LogDebug(ex, "Skipping inaccessible directory during junk scan: {DirectoryPath}", target.NormalizedPath);
                }
            }

            return candidates;
        }, ct);
    }

    public async Task<CleanupExecutionResult> ExecuteCleanupAsync(
        IEnumerable<CleanupCandidate> approvedItems,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(approvedItems);

        int filesRemoved = 0;
        int filesFailedOrInUse = 0;
        long bytesRecovered = 0;
        var errors = new List<string>();

        foreach (var item in approvedItems)
        {
            ct.ThrowIfCancellationRequested();

            if (!item.IsSelected)
                continue;

            if (IsProtectedPath(item.FilePath))
            {
                filesFailedOrInUse++;
                var msg = $"Blocked protected path: {item.FilePath}";
                errors.Add(msg);
                _logger.LogWarning("Refused to delete protected path: {FilePath}", item.FilePath);
                continue;
            }

            string normalizedPath;
            try
            {
                normalizedPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(item.FilePath));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
            {
                filesFailedOrInUse++;
                errors.Add($"Invalid path '{item.FilePath}': {ex.Message}");
                continue;
            }

            if (!File.Exists(normalizedPath))
            {
                filesFailedOrInUse++;
                errors.Add($"File not found: {normalizedPath}");
                continue;
            }

            try
            {
                var info = new FileInfo(normalizedPath);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    filesFailedOrInUse++;
                    errors.Add($"Skipped reparse point: {normalizedPath}");
                    continue;
                }

                long fileSize = info.Length;
                File.Delete(normalizedPath);
                filesRemoved++;
                bytesRecovered += fileSize;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                filesFailedOrInUse++;
                errors.Add($"{normalizedPath}: {ex.Message}");
                _logger.LogDebug(ex, "Failed to delete file {FilePath}", normalizedPath);
            }
        }

        var outcome = filesFailedOrInUse == 0
            ? "Success"
            : (filesRemoved > 0 ? "PartialSuccess" : "Failed");

        await _auditLogger.LogOperationAsync(
            "CleanupEngine",
            "ExecuteCleanup",
            $"Removed={filesRemoved}, FailedOrInUse={filesFailedOrInUse}, BytesRecovered={bytesRecovered}",
            outcome,
            ct);

        return new CleanupExecutionResult(filesRemoved, filesFailedOrInUse, bytesRecovered, errors);
    }

    public bool IsProtectedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        string normalizedPath;
        try
        {
            var expanded = Environment.ExpandEnvironmentVariables(path.Trim());
            if (!Path.IsPathFullyQualified(expanded) && !Path.IsPathRooted(expanded))
            {
                // Resolve relative paths (e.g., "..\foo") against current directory so traversal is evaluated canonically.
                normalizedPath = Path.GetFullPath(expanded);
            }
            else
            {
                normalizedPath = Path.GetFullPath(expanded);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
        {
            return true;
        }

        if (ContainsHardBlockedSegment(normalizedPath))
            return true;

        // Must reside strictly inside one of the allowlisted temp/cache roots.
        foreach (var allowedRoot in _allowedRootsWithTrailingSlash)
        {
            if (normalizedPath.StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool ContainsHardBlockedSegment(string normalizedPath)
    {
        var segments = normalizedPath.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        foreach (var segment in segments)
        {
            if (HardBlockedSegments.Contains(segment))
                return true;
        }

        return false;
    }

    private static IReadOnlyList<ScanTarget> BuildScanTargets()
    {
        var targets = new List<ScanTarget>();
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddTarget(string? rawPath, string category, CleanupRiskLevel risk, bool skipRecentlyModified)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return;

            try
            {
                var normalized = Path.GetFullPath(rawPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (ContainsHardBlockedSegment(normalized))
                    return;

                if (seenRoots.Add(normalized))
                    targets.Add(new ScanTarget(normalized, category, risk, skipRecentlyModified));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
            {
                // Ignore malformed environment paths.
            }
        }

        TryAddTarget(Path.GetTempPath(), "User Temp", CleanupRiskLevel.Safe, skipRecentlyModified: true);

        var windowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windowsFolder))
            TryAddTarget(Path.Combine(windowsFolder, "Temp"), "Windows Temp", CleanupRiskLevel.Safe, skipRecentlyModified: true);

        TryAddTarget(@"C:\Windows\Temp", "Windows Temp", CleanupRiskLevel.Safe, skipRecentlyModified: true);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            TryAddTarget(Path.Combine(localAppData, "Temp"), "Local AppData Temp", CleanupRiskLevel.Safe, skipRecentlyModified: true);
            TryAddTarget(Path.Combine(localAppData, "CrashDumps"), "Crash Dumps", CleanupRiskLevel.Low, skipRecentlyModified: false);

            AddBrowserCacheTargets(Path.Combine(localAppData, "Microsoft", "Edge", "User Data"), "Edge Cache", TryAddTarget);
            AddBrowserCacheTargets(Path.Combine(localAppData, "Google", "Chrome", "User Data"), "Chrome Cache", TryAddTarget);
        }

        return targets;
    }

    private static void AddBrowserCacheTargets(
        string userDataRoot,
        string category,
        Action<string?, string, CleanupRiskLevel, bool> addTarget)
    {
        addTarget(Path.Combine(userDataRoot, "Default", "Cache", "Cache_Data"), category, CleanupRiskLevel.Safe, false);

        if (!Directory.Exists(userDataRoot))
            return;

        try
        {
            foreach (var profileDir in Directory.EnumerateDirectories(userDataRoot, "Profile *"))
            {
                addTarget(Path.Combine(profileDir, "Cache", "Cache_Data"), category, CleanupRiskLevel.Safe, false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Ignore inaccessible profile directories.
        }
    }

    private static string EnsureTrailingSeparator(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed + Path.DirectorySeparatorChar;
    }

    private sealed record ScanTarget(
        string NormalizedPath,
        string Category,
        CleanupRiskLevel Risk,
        bool SkipRecentlyModified);
}
