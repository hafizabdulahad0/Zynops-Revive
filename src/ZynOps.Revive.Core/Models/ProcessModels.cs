namespace ZynOps.Revive.Core.Models;

public sealed record ProcessDetailInfo(
    int Pid,
    string Name,
    string ExecutablePath,
    string Publisher,
    long MemoryBytes,
    double CpuSeconds,
    int? ParentPid,
    string SignatureStatus,
    bool IsProtectedSystemProcess,
    string? CommandLine);
