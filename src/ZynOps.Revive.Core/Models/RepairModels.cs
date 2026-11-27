namespace ZynOps.Revive.Core.Models;

public enum RepairOperation
{
    SfcVerifyOnly,
    SfcScanNow,
    DismCheckHealth,
    DismScanHealth,
    DismRestoreHealth
}

public sealed record RepairCommandDefinition(
    RepairOperation Operation,
    string DisplayName,
    string Executable,
    string Arguments,
    string Purpose,
    bool RequiresElevation);

public sealed record RepairCommandResult(
    RepairOperation Operation,
    bool Success,
    int ExitCode,
    string Output,
    string Summary,
    bool ElevationRequired);
