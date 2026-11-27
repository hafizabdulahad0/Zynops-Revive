using ZynOps.Revive.Core.Enums;

namespace ZynOps.Revive.Core.Models;

public sealed record AuditLogEntry(
    long Id,
    DateTimeOffset Timestamp,
    string Module,
    string Operation,
    string Details,
    string Outcome);

public sealed record ScanIssue(
    string Category,
    string Title,
    string Description,
    IssueSeverity Severity,
    string Recommendation);

public sealed record ScanSummary(
    long Id,
    ScanType ScanType,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    string Status,
    IReadOnlyList<ScanIssue> Issues);

public sealed record ScanProgressEventArgs(
    int PercentComplete,
    string CurrentStep,
    string Details);

public sealed record SystemHealthAssessment(
    int HealthScore,
    string StatusLabel,
    string Summary,
    int StartupItemsCount,
    int InstalledAppsCount,
    int RunningProcessCount,
    string SecurityStatus,
    IReadOnlyList<ScanIssue> DetectedIssues);
