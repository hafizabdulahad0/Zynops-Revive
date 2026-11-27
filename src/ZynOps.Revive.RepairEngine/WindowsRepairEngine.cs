using System.Collections.Frozen;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.RepairEngine;

public sealed class WindowsRepairEngine : IRepairEngine
{
    private const string AuditModuleName = "RepairEngine";

    private static readonly string SfcExecutablePath = Path.Combine(Environment.SystemDirectory, "sfc.exe");
    private static readonly string DismExecutablePath = Path.Combine(Environment.SystemDirectory, "dism.exe");

    private static readonly IReadOnlyList<RepairCommandDefinition> OrderedDefinitions =
    [
        new(
            RepairOperation.SfcVerifyOnly,
            "SFC Verify Only",
            SfcExecutablePath,
            "/verifyonly",
            "Scans the integrity of all protected system files without making any changes.",
            RequiresElevation: true),
        new(
            RepairOperation.SfcScanNow,
            "SFC Scan Now",
            SfcExecutablePath,
            "/scannow",
            "Scans all protected system files and replaces corrupted files with a cached copy.",
            RequiresElevation: true),
        new(
            RepairOperation.DismCheckHealth,
            "DISM Check Health",
            DismExecutablePath,
            "/Online /Cleanup-Image /CheckHealth",
            "Checks whether the Windows component store has been flagged as corrupted.",
            RequiresElevation: true),
        new(
            RepairOperation.DismScanHealth,
            "DISM Scan Health",
            DismExecutablePath,
            "/Online /Cleanup-Image /ScanHealth",
            "Performs a deep scan of the Windows component store for corruption.",
            RequiresElevation: true),
        new(
            RepairOperation.DismRestoreHealth,
            "DISM Restore Health",
            DismExecutablePath,
            "/Online /Cleanup-Image /RestoreHealth",
            "Scans the Windows component store and automatically repairs detected corruption.",
            RequiresElevation: true)
    ];

    private static readonly FrozenDictionary<RepairOperation, RepairCommandDefinition> Allowlist =
        OrderedDefinitions.ToFrozenDictionary(static d => d.Operation);

    private readonly IElevationService _elevationService;
    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsRepairEngine> _logger;

    public WindowsRepairEngine(
        IElevationService elevationService,
        IAuditLogger auditLogger,
        ILogger<WindowsRepairEngine> logger)
    {
        _elevationService = elevationService ?? throw new ArgumentNullException(nameof(elevationService));
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IReadOnlyList<RepairCommandDefinition> GetAvailableOperations() => OrderedDefinitions;

    public async Task<RepairCommandResult> RunDiagnosticAsync(
        RepairOperation operation,
        IProgress<string>? outputProgress = null,
        CancellationToken ct = default)
    {
        if (!Allowlist.TryGetValue(operation, out var definition))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "Operation is not in the repair command allowlist.");
        }

        ct.ThrowIfCancellationRequested();

        if (definition.RequiresElevation && !_elevationService.IsElevated)
        {
            var message = $"Administrator privileges are required to run {definition.DisplayName}. Please restart the application as administrator.";
            _logger.LogWarning("Blocked {Operation} because the process is not elevated.", operation);
            await _auditLogger.LogOperationAsync(
                AuditModuleName,
                operation.ToString(),
                $"Blocked {definition.DisplayName}: administrator elevation required.",
                "ElevationRequired",
                ct);

            return new RepairCommandResult(
                operation,
                Success: false,
                ExitCode: -1,
                Output: string.Empty,
                Summary: message,
                ElevationRequired: true);
        }

        var outputBuilder = new StringBuilder();
        var outputLock = new object();

        void AppendLine(string? data)
        {
            if (string.IsNullOrEmpty(data))
            {
                return;
            }

            lock (outputLock)
            {
                outputBuilder.AppendLine(data);
            }

            outputProgress?.Report(data);
        }

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = definition.Executable,
                Arguments = definition.Arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            },
            EnableRaisingEvents = true
        };

        process.OutputDataReceived += (_, e) => AppendLine(e.Data);
        process.ErrorDataReceived += (_, e) => AppendLine(e.Data);

        try
        {
            _logger.LogInformation("Starting {DisplayName}: {Executable} {Arguments}", definition.DisplayName, definition.Executable, definition.Arguments);

            if (!process.Start())
            {
                const string startFailed = "Failed to start repair process.";
                await _auditLogger.LogOperationAsync(AuditModuleName, operation.ToString(), startFailed, "Failed", ct);
                return new RepairCommandResult(operation, false, -1, string.Empty, startFailed, ElevationRequired: false);
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(ct);

            // Ensure asynchronous output handlers flush any remaining buffered lines.
            process.WaitForExit();

            string capturedOutput;
            lock (outputLock)
            {
                capturedOutput = outputBuilder.ToString().TrimEnd();
            }

            var success = process.ExitCode == 0;
            var summary = success
                ? $"{definition.DisplayName} completed successfully."
                : $"{definition.DisplayName} completed with exit code {process.ExitCode}.";

            await _auditLogger.LogOperationAsync(
                AuditModuleName,
                operation.ToString(),
                $"Executed {definition.Executable} {definition.Arguments} (ExitCode={process.ExitCode}).",
                success ? "Success" : "Failed",
                ct);

            return new RepairCommandResult(
                operation,
                success,
                process.ExitCode,
                capturedOutput,
                summary,
                ElevationRequired: false);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Repair operation {Operation} was cancelled.", operation);

            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception killEx)
            {
                _logger.LogDebug(killEx, "Failed to kill cancelled repair process for {Operation}.", operation);
            }

            await _auditLogger.LogOperationAsync(
                AuditModuleName,
                operation.ToString(),
                $"Cancelled {definition.DisplayName}.",
                "Cancelled",
                CancellationToken.None);

            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error executing repair operation {Operation}.", operation);

            string capturedOutput;
            lock (outputLock)
            {
                capturedOutput = outputBuilder.ToString().TrimEnd();
            }

            await _auditLogger.LogOperationAsync(
                AuditModuleName,
                operation.ToString(),
                $"Error executing {definition.DisplayName}: {ex.Message}",
                "Failed",
                CancellationToken.None);

            return new RepairCommandResult(
                operation,
                Success: false,
                ExitCode: -1,
                Output: capturedOutput,
                Summary: $"Failed to execute {definition.DisplayName}: {ex.Message}",
                ElevationRequired: false);
        }
    }
}
