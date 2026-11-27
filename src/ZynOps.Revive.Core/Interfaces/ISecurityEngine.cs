using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.Core.Interfaces;

public interface ISecurityEngine
{
    Task<DefenderStatusInfo> GetDefenderStatusAsync(CancellationToken ct = default);
    Task<FileInvestigationResult> InvestigateFileAsync(string filePath, CancellationToken ct = default);
    Task<(bool Success, string Output)> TriggerDefenderQuickScanAsync(CancellationToken ct = default);
}
