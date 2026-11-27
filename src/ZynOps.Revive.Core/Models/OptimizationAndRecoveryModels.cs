using ZynOps.Revive.Core.Enums;

namespace ZynOps.Revive.Core.Models;

public sealed record OptimizationRecommendation(
    string Id,
    string Title,
    string Category,
    HardwareTier TargetTier,
    string Reason,
    string ExpectedBenefit,
    string RiskLevel,
    string OriginalConfig,
    string ProposedConfig,
    string RollbackInstructions);

public sealed record ConfigurationSnapshot(
    long Id,
    DateTimeOffset CreatedAt,
    string OperationType,
    string ModuleName,
    string Description,
    string OriginalConfigJson,
    string NewConfigJson,
    bool IsRestored,
    DateTimeOffset? RestoredAt);
