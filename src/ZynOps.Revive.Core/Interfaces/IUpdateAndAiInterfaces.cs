using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.Core.Interfaces;

public interface IUpdateAssessment
{
    Task<WindowsCompatibilityReport> AssessSystemAsync(HardwareProfile profile, CancellationToken ct = default);
}

public interface IAiDiagnosticAssistant
{
    Task<AiDiagnosticResponse> AskAsync(
        string question,
        HardwareProfile profile,
        LiveSystemMetrics metrics,
        SystemHealthAssessment? health,
        CancellationToken ct = default);
}
