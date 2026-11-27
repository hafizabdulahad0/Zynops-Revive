using System.Diagnostics;
using System.Management;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.SecurityEngine;

public sealed class WindowsSecurityEngine : ISecurityEngine
{
    private const string DefenderWmiScope = @"\\.\root\Microsoft\Windows\Defender";
    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<WindowsSecurityEngine> _logger;

    public WindowsSecurityEngine(
        IAuditLogger auditLogger,
        ILogger<WindowsSecurityEngine> logger)
    {
        _auditLogger = auditLogger;
        _logger = logger;
    }

    public Task<DefenderStatusInfo> GetDefenderStatusAsync(CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var scope = new ManagementScope(DefenderWmiScope);
                scope.Connect();

                using var searcher = new ManagementObjectSearcher(
                    scope,
                    new ObjectQuery("SELECT AntivirusEnabled, RealTimeProtectionEnabled, IsTamperProtected, AntivirusSignatureVersion, QuickScanEndTime, FullScanEndTime FROM MSFT_MpComputerStatus"));

                using var results = searcher.Get();
                foreach (ManagementObject obj in results)
                {
                    using (obj)
                    {
                        bool avEnabled = ReadBool(obj, "AntivirusEnabled");
                        bool rtpEnabled = ReadBool(obj, "RealTimeProtectionEnabled");
                        bool tamperProtected = ReadBool(obj, "IsTamperProtected");
                        string sigVersion = obj["AntivirusSignatureVersion"]?.ToString() ?? "Unknown";
                        DateTimeOffset? lastQuickScan = ReadWmiDateTime(obj, "QuickScanEndTime");
                        DateTimeOffset? lastFullScan = ReadWmiDateTime(obj, "FullScanEndTime");

                        string summary = avEnabled && rtpEnabled
                            ? "Windows Defender antivirus and real-time protection are active."
                            : avEnabled
                                ? "Windows Defender antivirus is enabled, but real-time protection is disabled."
                                : "Windows Defender antivirus is disabled or managed by another security provider.";

                        return new DefenderStatusInfo(
                            IsAntivirusEnabled: avEnabled,
                            IsRealTimeProtectionEnabled: rtpEnabled,
                            IsTamperProtected: tamperProtected,
                            SignatureVersion: sigVersion,
                            LastQuickScanTime: lastQuickScan,
                            LastFullScanTime: lastFullScan,
                            StatusSummary: summary);
                    }
                }

                return new DefenderStatusInfo(
                    false, false, false, "Unavailable", null, null,
                    "Windows Defender status returned no WMI records.");
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "Insufficient permissions to query Windows Defender WMI status.");
                return new DefenderStatusInfo(
                    false, false, false, "Unavailable", null, null,
                    "Windows Defender WMI status requires elevated permissions or local policy access.");
            }
            catch (ManagementException ex)
            {
                _logger.LogWarning(ex, "Failed to query Windows Defender WMI status (ErrorCode: {ErrorCode}).", ex.ErrorCode);
                string message = ex.ErrorCode == ManagementStatus.AccessDenied
                    ? "Access denied querying Windows Defender WMI status under standard user permissions."
                    : $"Windows Defender WMI status unavailable ({ex.ErrorCode}).";

                return new DefenderStatusInfo(
                    false, false, false, "Unavailable", null, null, message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Unexpected error querying Windows Defender status.");
                return new DefenderStatusInfo(
                    false, false, false, "Unavailable", null, null,
                    $"Unable to read Windows Defender status: {ex.Message}");
            }
        }, ct);
    }

    public async Task<FileInvestigationResult> InvestigateFileAsync(string filePath, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return new FileInvestigationResult(
                FilePath: filePath ?? string.Empty,
                Exists: false,
                SizeBytes: 0,
                Sha256Hash: string.Empty,
                SignatureStatus: "InvalidPath",
                SignerName: string.Empty,
                Publisher: string.Empty,
                AssessmentNote: "No file path was provided for inspection.");
        }

        string fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
        {
            return new FileInvestigationResult(
                FilePath: fullPath,
                Exists: false,
                SizeBytes: 0,
                Sha256Hash: string.Empty,
                SignatureStatus: "NotFound",
                SignerName: string.Empty,
                Publisher: string.Empty,
                AssessmentNote: "File does not exist at the specified path.");
        }

        try
        {
            var fileInfo = new FileInfo(fullPath);
            long sizeBytes = fileInfo.Length;

            string sha256Hash;
            await using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 81920, useAsync: true))
            {
                byte[] hashBytes = await SHA256.HashDataAsync(stream, ct);
                sha256Hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
            }

            var (signatureStatus, signerName) = InspectAuthenticodeSignature(fullPath);
            string publisher = ReadFilePublisher(fullPath);
            string assessmentNote = BuildFactualAssessmentNote(sizeBytes, signatureStatus, signerName, publisher);

            return new FileInvestigationResult(
                FilePath: fullPath,
                Exists: true,
                SizeBytes: sizeBytes,
                Sha256Hash: sha256Hash,
                SignatureStatus: signatureStatus,
                SignerName: signerName,
                Publisher: publisher,
                AssessmentNote: assessmentNote);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to investigate file {FilePath}.", fullPath);
            return new FileInvestigationResult(
                FilePath: fullPath,
                Exists: true,
                SizeBytes: 0,
                Sha256Hash: string.Empty,
                SignatureStatus: "Unavailable",
                SignerName: string.Empty,
                Publisher: string.Empty,
                AssessmentNote: $"File exists, but inspection failed: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Output)> TriggerDefenderQuickScanAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        string? mpCmdRunPath = ResolveMpCmdRunPath();
        if (string.IsNullOrWhiteSpace(mpCmdRunPath))
        {
            const string missingMsg = "MpCmdRun.exe was not found in Windows Defender installation directories.";
            await _auditLogger.LogOperationAsync("SecurityEngine", "TriggerDefenderQuickScan", missingMsg, "NotFound", ct);
            return (false, missingMsg);
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = mpCmdRunPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-Scan");
            psi.ArgumentList.Add("-ScanType");
            psi.ArgumentList.Add("1");

            using var process = Process.Start(psi);
            if (process is null)
            {
                const string startFailMsg = "Failed to start MpCmdRun.exe process.";
                await _auditLogger.LogOperationAsync("SecurityEngine", "TriggerDefenderQuickScan", startFailMsg, "Failed", ct);
                return (false, startFailMsg);
            }

            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            Task<string> stderrTask = process.StandardError.ReadToEndAsync(ct);

            await process.WaitForExitAsync(ct);

            string stdout = (await stdoutTask).Trim();
            string stderr = (await stderrTask).Trim();
            string combinedOutput = string.IsNullOrWhiteSpace(stderr)
                ? stdout
                : string.IsNullOrWhiteSpace(stdout) ? stderr : $"{stdout}{Environment.NewLine}{stderr}";

            bool success = process.ExitCode == 0;
            string outcome = success ? "Success" : $"ExitCode_{process.ExitCode}";
            string details = $"MpCmdRun.exe -Scan -ScanType 1 exited with code {process.ExitCode}.";

            await _auditLogger.LogOperationAsync("SecurityEngine", "TriggerDefenderQuickScan", details, outcome, ct);

            return (success, string.IsNullOrWhiteSpace(combinedOutput) ? details : combinedOutput);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Error executing Windows Defender quick scan.");
            string err = $"Error running MpCmdRun.exe: {ex.Message}";
            await _auditLogger.LogOperationAsync("SecurityEngine", "TriggerDefenderQuickScan", err, "Error", ct);
            return (false, err);
        }
    }

    private static (string SignatureStatus, string SignerName) InspectAuthenticodeSignature(string filePath)
    {
        try
        {
#pragma warning disable SYSLIB0057 // CreateFromSignedFile is the standard .NET API for Authenticode extraction on PE binaries
            using var cert = X509Certificate.CreateFromSignedFile(filePath);
#pragma warning restore SYSLIB0057
            using var cert2 = new X509Certificate2(cert);
            bool valid = cert2.Verify();
            string signerName = cert2.GetNameInfo(X509NameType.SimpleName, false);
            if (string.IsNullOrWhiteSpace(signerName))
            {
                signerName = cert2.Subject;
            }

            return (valid ? "Signed (Valid)" : "Signed (Unverified)", signerName);
        }
        catch (CryptographicException)
        {
            return ("Unsigned", string.Empty);
        }
        catch
        {
            return ("Unavailable", string.Empty);
        }
    }

    private static string ReadFilePublisher(string filePath)
    {
        try
        {
            var versionInfo = FileVersionInfo.GetVersionInfo(filePath);
            return versionInfo.CompanyName?.Trim() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string BuildFactualAssessmentNote(long sizeBytes, string signatureStatus, string signerName, string publisher)
    {
        string sigSummary = signatureStatus switch
        {
            "Signed (Valid)" => $"Valid Authenticode signature{(string.IsNullOrWhiteSpace(signerName) ? string.Empty : $" from '{signerName}'")}.",
            "Signed (Unverified)" => $"Authenticode signature present{(string.IsNullOrWhiteSpace(signerName) ? string.Empty : $" ('{signerName}')")}, but chain verification failed.",
            "Unsigned" => "No Authenticode digital signature found (common for non-PE files or unsigned binaries).",
            _ => $"Digital signature status: {signatureStatus}."
        };

        string pubSummary = string.IsNullOrWhiteSpace(publisher)
            ? "No version-info publisher metadata."
            : $"Publisher metadata: '{publisher}'.";

        return $"File size: {sizeBytes:N0} bytes. {sigSummary} {pubSummary} Static metadata check only; not a malware verdict.";
    }

    private static string? ResolveMpCmdRunPath()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            string defaultPath = Path.Combine(programFiles, "Windows Defender", "MpCmdRun.exe");
            if (File.Exists(defaultPath))
            {
                return defaultPath;
            }
        }

        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (!string.IsNullOrWhiteSpace(programData))
        {
            string platformRoot = Path.Combine(programData, "Microsoft", "Windows Defender", "Platform");
            if (Directory.Exists(platformRoot))
            {
                var candidates = Directory
                    .EnumerateDirectories(platformRoot)
                    .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase);

                foreach (string dir in candidates)
                {
                    string candidate = Path.Combine(dir, "MpCmdRun.exe");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    private static bool ReadBool(ManagementBaseObject obj, string propertyName)
    {
        object? value = obj[propertyName];
        return value is bool b && b;
    }

    private static DateTimeOffset? ReadWmiDateTime(ManagementBaseObject obj, string propertyName)
    {
        string? raw = obj[propertyName]?.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            DateTime dt = ManagementDateTimeConverter.ToDateTime(raw);
            return new DateTimeOffset(dt);
        }
        catch
        {
            return null;
        }
    }
}
