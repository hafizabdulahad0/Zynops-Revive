using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.Core.Interfaces;

public interface IOptimizationEngine
{
    IReadOnlyList<OptimizationRecommendation> AnalyzeAndRecommend(
        HardwareProfile profile,
        SystemHealthAssessment? health = null);
}

public interface IRecoveryManager
{
    Task<long> CreateSnapshotAsync(
        string operationType,
        string moduleName,
        string description,
        string originalConfigJson,
        string newConfigJson,
        CancellationToken ct = default);

    Task<IReadOnlyList<ConfigurationSnapshot>> GetSnapshotsAsync(CancellationToken ct = default);

    Task<bool> MarkSnapshotRestoredAsync(long snapshotId, CancellationToken ct = default);
}
