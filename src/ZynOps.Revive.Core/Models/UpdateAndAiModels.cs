namespace ZynOps.Revive.Core.Models;

public sealed record WindowsCompatibilityReport(
    string Edition,
    string DisplayVersion,
    int BuildNumber,
    int Ubr,
    bool IsWindows11,
    bool IsWindows10Eos,
    bool HasTpm20,
    bool IsSecureBootEnabled,
    bool MeetsRamRequirement,
    bool MeetsStorageRequirement,
    bool IsWindows11Eligible,
    string Summary,
    IReadOnlyList<string> Recommendations);

public sealed record AiDiagnosticResponse(
    string Answer,
    IReadOnlyList<string> EvidenceUsed,
    IReadOnlyList<string> RecommendedActions,
    string SafetyNote);
