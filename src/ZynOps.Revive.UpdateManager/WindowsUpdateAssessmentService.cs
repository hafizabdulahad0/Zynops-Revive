using System.Management;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.UpdateManager;

/// <summary>
/// Assesses Windows 10/11 support status and official Windows 11 upgrade eligibility
/// without bypassing Microsoft hardware requirements.
/// </summary>
public sealed class WindowsUpdateAssessmentService : IUpdateAssessment
{
    public const ulong MinimumRamBytes = 4UL * 1024 * 1024 * 1024;      // 4 GB
    public const ulong MinimumStorageBytes = 64UL * 1024 * 1024 * 1024; // 64 GB

    private static readonly DateTimeOffset Windows10EosDateUtc = new(2025, 10, 14, 0, 0, 0, TimeSpan.Zero);

    private readonly ILogger<WindowsUpdateAssessmentService> _logger;

    public WindowsUpdateAssessmentService(ILogger<WindowsUpdateAssessmentService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<WindowsCompatibilityReport> AssessSystemAsync(HardwareProfile profile, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ct.ThrowIfCancellationRequested();

        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            bool hasTpm20 = CheckTpm20();
            ct.ThrowIfCancellationRequested();
            bool isSecureBootEnabled = CheckSecureBootEnabled();

            return EvaluateCompatibility(profile, hasTpm20, isSecureBootEnabled);
        }, ct);
    }

    /// <summary>
    /// Evaluates Windows 10 EOS / ESU status and official Windows 11 eligibility from a hardware profile
    /// and probed firmware security flags.
    /// </summary>
    public static WindowsCompatibilityReport EvaluateCompatibility(
        HardwareProfile profile,
        bool hasTpm20,
        bool isSecureBootEnabled)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var os = profile.WindowsOs;
        bool isWindows11 = os.IsWindows11 || os.BuildNumber >= 22000;
        bool isWindows10Eos = !isWindows11 && (os.IsEndOfStandardSupport || DateTimeOffset.UtcNow >= Windows10EosDateUtc);

        bool meetsRam = profile.Memory.TotalBytes >= MinimumRamBytes;

        var systemVolume = profile.StorageDrives
            .SelectMany(d => d.Volumes)
            .FirstOrDefault(v => v.IsSystemDrive)
            ?? profile.StorageDrives
                .SelectMany(d => d.Volumes)
                .FirstOrDefault(v => v.DriveLetter.StartsWith("C", StringComparison.OrdinalIgnoreCase));

        bool meetsStorage = systemVolume is not null && systemVolume.TotalBytes >= MinimumStorageBytes;

        bool meetsHardwareRequirements = hasTpm20 && isSecureBootEnabled && meetsRam && meetsStorage;
        bool isWindows11Eligible = isWindows11 || meetsHardwareRequirements;

        var recommendations = new List<string>();
        string summary;

        if (isWindows11)
        {
            summary = $"Running Windows 11 ({os.EditionName}, {os.DisplayVersion}, Build {os.BuildNumber}.{os.Ubr}).";
            recommendations.Add("Keep Windows Update enabled for cumulative security and quality updates.");

            if (!hasTpm20)
            {
                recommendations.Add("TPM 2.0 was not detected (or requires administrator elevation to query); verify fTPM/PTT is enabled in UEFI.");
            }

            if (!isSecureBootEnabled)
            {
                recommendations.Add("Secure Boot is currently disabled or unreadable; enabling UEFI Secure Boot improves boot integrity.");
            }
        }
        else if (isWindows11Eligible)
        {
            summary = isWindows10Eos
                ? $"Windows 10 ({os.DisplayVersion}, Build {os.BuildNumber}.{os.Ubr}) has reached End of Standard Support, and this PC meets official Windows 11 hardware checks (TPM 2.0, Secure Boot, RAM, and Storage)."
                : $"Windows 10 ({os.DisplayVersion}, Build {os.BuildNumber}.{os.Ubr}) meets official Windows 11 hardware checks (TPM 2.0, Secure Boot, RAM, and Storage).";

            recommendations.Add("Back up important files and use the official Windows 11 Installation Assistant or Windows Update to upgrade.");
            recommendations.Add("Verify your CPU model is on Microsoft's supported Windows 11 processor list before upgrading.");
            if (isWindows10Eos)
            {
                recommendations.Add("If you cannot upgrade immediately, enroll in Microsoft Windows 10 Extended Security Updates (ESU) to keep receiving critical security patches.");
            }
        }
        else
        {
            var gaps = new List<string>();
            if (!hasTpm20)
            {
                gaps.Add("TPM 2.0 not detected/enabled");
                recommendations.Add("Check UEFI/BIOS settings to enable TPM 2.0 (AMD fTPM or Intel PTT) if supported by your motherboard.");
            }

            if (!isSecureBootEnabled)
            {
                gaps.Add("UEFI Secure Boot disabled");
                recommendations.Add("Enable UEFI boot mode and Secure Boot in firmware settings (ensure system disk uses GPT partitioning first).");
            }

            if (!meetsRam)
            {
                gaps.Add($"RAM below 4 GB ({FormatHelper.FormatBytes(profile.Memory.TotalBytes)})");
                recommendations.Add("Upgrade system memory to at least 4 GB (8 GB+ recommended for smooth Windows 11 performance).");
            }

            if (!meetsStorage)
            {
                string currentSize = systemVolume is null ? "unknown" : FormatHelper.FormatBytes(systemVolume.TotalBytes);
                gaps.Add($"System drive below 64 GB ({currentSize})");
                recommendations.Add("Upgrade or expand the system drive to at least 64 GB of total capacity.");
            }

            string eosPrefix = isWindows10Eos
                ? "Windows 10 has reached End of Standard Support (EOS) and"
                : "This Windows 10 system";

            summary = $"{eosPrefix} does not currently meet all official Windows 11 requirements ({string.Join("; ", gaps)}).";

            recommendations.Add("ZynOps Revive does not bypass Microsoft's Windows 11 hardware requirements; unsupported installs may miss security updates.");
            if (isWindows10Eos)
            {
                recommendations.Add("Consider Microsoft's official Windows 10 Extended Security Updates (ESU) program or a supported OS if hardware cannot be upgraded.");
            }
        }

        return new WindowsCompatibilityReport(
            Edition: os.EditionName,
            DisplayVersion: os.DisplayVersion,
            BuildNumber: os.BuildNumber,
            Ubr: os.Ubr,
            IsWindows11: isWindows11,
            IsWindows10Eos: isWindows10Eos,
            HasTpm20: hasTpm20,
            IsSecureBootEnabled: isSecureBootEnabled,
            MeetsRamRequirement: meetsRam,
            MeetsStorageRequirement: meetsStorage,
            IsWindows11Eligible: isWindows11Eligible,
            Summary: summary,
            Recommendations: recommendations);
    }

    private bool CheckTpm20()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftTpm");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery("SELECT SpecVersion, IsEnabled_InitialValue, IsActivated_InitialValue FROM Win32_Tpm"));

            foreach (ManagementObject tpm in searcher.Get())
            {
                string? specVersion = tpm["SpecVersion"]?.ToString();
                bool isEnabled = tpm["IsEnabled_InitialValue"] is not bool enabled || enabled;
                bool isActivated = tpm["IsActivated_InitialValue"] is not bool activated || activated;

                if (!string.IsNullOrWhiteSpace(specVersion)
                    && specVersion.Contains("2.0", StringComparison.OrdinalIgnoreCase)
                    && isEnabled
                    && isActivated)
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            _logger.LogWarning(ex, "Unable to query Win32_Tpm from WMI (may require elevation or TPM may be absent).");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error checking TPM 2.0 status.");
        }

        return false;
    }

    private bool CheckSecureBootEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", writable: false);
            object? value = key?.GetValue("UEFISecureBootEnabled");
            if (value is not null)
            {
                return Convert.ToInt32(value) == 1;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to read UEFI Secure Boot registry state.");
        }

        return false;
    }
}
