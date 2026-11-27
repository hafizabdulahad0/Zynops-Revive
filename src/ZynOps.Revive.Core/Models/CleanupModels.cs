namespace ZynOps.Revive.Core.Models;

public enum CleanupRiskLevel
{
    Safe,
    Low,
    Moderate
}

public sealed record CleanupCandidate(
    string FilePath,
    string DirectoryPath,
    string Category,
    long SizeBytes,
    CleanupRiskLevel Risk,
    DateTimeOffset LastModified,
    bool IsSelected = true);

public sealed record CleanupExecutionResult(
    int FilesRemoved,
    int FilesFailedOrInUse,
    long BytesRecovered,
    IReadOnlyList<string> Errors);
