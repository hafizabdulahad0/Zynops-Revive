using System.Diagnostics;
using System.Management;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.ProcessManager;

public sealed class WindowsProcessAnalyzer : IProcessAnalyzer
{
    public static readonly IReadOnlySet<string> ProtectedProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Idle",
        "System",
        "Registry",
        "smss",
        "csrss",
        "wininit",
        "services",
        "lsass",
        "svchost",
        "winlogon",
        "dwm",
        "fontdrvhost",
        "Memory Compression"
    };

    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsProcessAnalyzer> _logger;

    public WindowsProcessAnalyzer(IAuditLogger auditLogger, ILogger<WindowsProcessAnalyzer> logger)
    {
        _auditLogger = auditLogger;
        _logger = logger;
    }

    public static bool IsProtectedSystemProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return false;

        var normalized = processName.Trim();
        if (normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^4];

        return ProtectedProcessNames.Contains(normalized);
    }

    public Task<IReadOnlyList<ProcessDetailInfo>> GetRunningProcessesAsync(CancellationToken ct = default) => Task.Run<IReadOnlyList<ProcessDetailInfo>>(() =>
    {
        ct.ThrowIfCancellationRequested();

        var wmiData = QueryWmiProcessMetadata(ct);
        var results = new List<ProcessDetailInfo>();

        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                ct.ThrowIfCancellationRequested();

                int pid = proc.Id;
                string name;
                try
                {
                    name = proc.ProcessName;
                }
                catch
                {
                    name = $"PID-{pid}";
                }

                wmiData.TryGetValue(pid, out var wmi);

                string executablePath = TryGetExecutablePath(proc, wmi.ExecutablePath);
                long memoryBytes = TryGetMemoryBytes(proc);
                double cpuSeconds = TryGetCpuSeconds(proc);
                string publisher = TryGetPublisher(executablePath);
                string signatureStatus = TryGetSignatureStatus(executablePath);
                bool isProtected = pid is 0 or 4 || IsProtectedSystemProcess(name);

                results.Add(new ProcessDetailInfo(
                    Pid: pid,
                    Name: name,
                    ExecutablePath: executablePath,
                    Publisher: publisher,
                    MemoryBytes: memoryBytes,
                    CpuSeconds: cpuSeconds,
                    ParentPid: wmi.ParentPid,
                    SignatureStatus: signatureStatus,
                    IsProtectedSystemProcess: isProtected,
                    CommandLine: wmi.CommandLine));
            }
        }

        return results
            .OrderByDescending(p => p.MemoryBytes)
            .ToList();
    }, ct);

    public async Task<(bool Success, string Message)> TryTerminateProcessAsync(int pid, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (pid <= 0 || pid == 4)
        {
            string systemName = pid == 0 ? "Idle" : pid == 4 ? "System" : $"PID {pid}";
            string message = $"Refused to terminate protected system process '{systemName}' (PID {pid}).";
            await _auditLogger.LogOperationAsync("ProcessManager", "TerminateProcess", $"PID={pid}; Name={systemName}", "Refused", ct);
            _logger.LogWarning("Blocked termination attempt for protected system process {Name} (PID {Pid})", systemName, pid);
            return (false, message);
        }

        Process? process = null;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            string message = $"Process with PID {pid} was not found or has already exited.";
            await _auditLogger.LogOperationAsync("ProcessManager", "TerminateProcess", $"PID={pid}", "NotFound", ct);
            return (false, message);
        }
        catch (Exception ex)
        {
            string message = $"Failed to inspect process (PID {pid}): {ex.Message}";
            await _auditLogger.LogOperationAsync("ProcessManager", "TerminateProcess", $"PID={pid}; Error={ex.Message}", "Failed", ct);
            _logger.LogWarning(ex, "Failed to inspect process PID {Pid} before termination", pid);
            return (false, message);
        }

        using (process)
        {
            string name = process.ProcessName;
            if (IsProtectedSystemProcess(name))
            {
                string message = $"Refused to terminate protected system process '{name}' (PID {pid}).";
                await _auditLogger.LogOperationAsync("ProcessManager", "TerminateProcess", $"PID={pid}; Name={name}", "Refused", ct);
                _logger.LogWarning("Blocked termination attempt for protected system process {Name} (PID {Pid})", name, pid);
                return (false, message);
            }

            try
            {
                process.Kill();
                string message = $"Terminated process '{name}' (PID {pid}).";
                await _auditLogger.LogOperationAsync("ProcessManager", "TerminateProcess", $"PID={pid}; Name={name}", "Success", ct);
                _logger.LogInformation("Terminated process {Name} (PID {Pid})", name, pid);
                return (true, message);
            }
            catch (Exception ex)
            {
                string message = $"Failed to terminate process '{name}' (PID {pid}): {ex.Message}";
                await _auditLogger.LogOperationAsync("ProcessManager", "TerminateProcess", $"PID={pid}; Name={name}; Error={ex.Message}", "Failed", ct);
                _logger.LogWarning(ex, "Failed to terminate process {Name} (PID {Pid})", name, pid);
                return (false, message);
            }
        }
    }

    private Dictionary<int, (int? ParentPid, string? CommandLine, string? ExecutablePath)> QueryWmiProcessMetadata(CancellationToken ct)
    {
        var map = new Dictionary<int, (int? ParentPid, string? CommandLine, string? ExecutablePath)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, ParentProcessId, CommandLine, ExecutablePath FROM Win32_Process");
            foreach (ManagementObject obj in searcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                using (obj)
                {
                    if (obj["ProcessId"] is null)
                        continue;

                    int pid = Convert.ToInt32(obj["ProcessId"]);
                    int? parentPid = obj["ParentProcessId"] is not null
                        ? Convert.ToInt32(obj["ParentProcessId"])
                        : null;
                    string? commandLine = obj["CommandLine"]?.ToString();
                    string? exePath = obj["ExecutablePath"]?.ToString();

                    map[pid] = (parentPid, commandLine, exePath);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WMI Win32_Process query failed; continuing with Process.GetProcesses metadata only");
        }

        return map;
    }

    private static string TryGetExecutablePath(Process proc, string? wmiExecutablePath)
    {
        try
        {
            var modulePath = proc.MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(modulePath))
                return modulePath;
        }
        catch
        {
            // Protected or elevated process; fall back to WMI path if available.
        }

        return wmiExecutablePath ?? string.Empty;
    }

    private static long TryGetMemoryBytes(Process proc)
    {
        try
        {
            return proc.WorkingSet64;
        }
        catch
        {
            return 0;
        }
    }

    private static double TryGetCpuSeconds(Process proc)
    {
        try
        {
            return proc.TotalProcessorTime.TotalSeconds;
        }
        catch
        {
            return 0;
        }
    }

    private static string TryGetPublisher(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return "Unknown";

        try
        {
            var info = FileVersionInfo.GetVersionInfo(executablePath);
            if (!string.IsNullOrWhiteSpace(info.CompanyName))
                return info.CompanyName.Trim();
        }
        catch
        {
            // Ignore inaccessible files.
        }

        return "Unknown";
    }

    private static string TryGetSignatureStatus(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return "Unavailable";

        try
        {
#pragma warning disable SYSLIB0057 // CreateFromSignedFile is the standard .NET API for Authenticode extraction on PE binaries
            using var cert = X509Certificate.CreateFromSignedFile(executablePath);
#pragma warning restore SYSLIB0057
            using var cert2 = new X509Certificate2(cert);
            return cert2.Verify() ? "Signed (Valid)" : "Signed (Unverified)";
        }
        catch (CryptographicException)
        {
            return "Unsigned";
        }
        catch
        {
            return "Unavailable";
        }
    }
}
