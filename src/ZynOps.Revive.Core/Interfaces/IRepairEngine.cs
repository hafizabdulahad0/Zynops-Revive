using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.Core.Interfaces;

public interface IRepairEngine
{
    IReadOnlyList<RepairCommandDefinition> GetAvailableOperations();
    Task<RepairCommandResult> RunDiagnosticAsync(RepairOperation operation, IProgress<string>? outputProgress = null, CancellationToken ct = default);
}
