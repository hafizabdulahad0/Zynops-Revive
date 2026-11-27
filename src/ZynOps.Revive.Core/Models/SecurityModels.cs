namespace ZynOps.Revive.Core.Models;

public sealed record DefenderStatusInfo(
    bool IsAntivirusEnabled,
    bool IsRealTimeProtectionEnabled,
    bool IsTamperProtected,
    string SignatureVersion,
    DateTimeOffset? LastQuickScanTime,
    DateTimeOffset? LastFullScanTime,
    string StatusSummary);

public sealed record FileInvestigationResult(
    string FilePath,
    bool Exists,
    long SizeBytes,
    string Sha256Hash,
    string SignatureStatus,
    string SignerName,
    string Publisher,
    string AssessmentNote);
