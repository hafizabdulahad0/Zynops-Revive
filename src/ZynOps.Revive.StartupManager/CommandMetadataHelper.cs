using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ZynOps.Revive.StartupManager;

public static class CommandMetadataHelper
{
    /// <summary>
    /// Safely splits a Windows command line into its executable path and arguments
    /// without invoking a shell.
    /// </summary>
    public static (string ExecutablePath, string Arguments) ParseCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return (string.Empty, string.Empty);

        string expanded = Environment.ExpandEnvironmentVariables(command.Trim());
        if (string.IsNullOrWhiteSpace(expanded))
            return (string.Empty, string.Empty);

        if (expanded.StartsWith('"'))
        {
            int closingQuote = expanded.IndexOf('"', 1);
            if (closingQuote > 1)
            {
                string exe = expanded[1..closingQuote].Trim();
                string args = expanded[(closingQuote + 1)..].Trim();
                return (exe, args);
            }
        }

        // Unquoted command: check if the full string is an existing file path (spaces without args).
        if (TryFileExists(expanded))
            return (expanded, string.Empty);

        // Try splitting at known executable extensions followed by whitespace (handles unquoted paths with spaces).
        ReadOnlySpan<string> extensions = [".exe", ".bat", ".cmd", ".msi", ".msc", ".com"];
        int searchFrom = 0;
        while (searchFrom < expanded.Length)
        {
            int bestIdx = -1;
            int bestLen = 0;
            foreach (var ext in extensions)
            {
                int idx = expanded.IndexOf(ext, searchFrom, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0 && (bestIdx < 0 || idx < bestIdx))
                {
                    bestIdx = idx;
                    bestLen = ext.Length;
                }
            }

            if (bestIdx < 0)
                break;

            int endOfExe = bestIdx + bestLen;
            if (endOfExe == expanded.Length || char.IsWhiteSpace(expanded[endOfExe]))
            {
                string candidate = expanded[..endOfExe].Trim();
                string remainder = expanded[endOfExe..].Trim();
                if (TryFileExists(candidate) || !candidate.Contains(' '))
                    return (candidate, remainder);
            }

            searchFrom = endOfExe;
        }

        // Fallback: split on first whitespace.
        int firstSpace = expanded.IndexOf(' ');
        if (firstSpace > 0)
        {
            return (expanded[..firstSpace].Trim(), expanded[(firstSpace + 1)..].Trim());
        }

        return (expanded, string.Empty);
    }

    public static string TryGetPublisher(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !TryFileExists(executablePath))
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

    public static string TryGetSignatureStatus(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !TryFileExists(executablePath))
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

    internal static bool TryFileExists(string path)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(path) &&
                   path.IndexOfAny(Path.GetInvalidPathChars()) < 0 &&
                   File.Exists(path);
        }
        catch
        {
            return false;
        }
    }
}
