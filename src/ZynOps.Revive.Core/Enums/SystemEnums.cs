namespace ZynOps.Revive.Core.Enums;

public enum HardwareTier
{
    LowEnd,
    Balanced,
    HighPerformance
}

public enum StorageMediaType
{
    Unknown,
    Hdd,
    Ssd,
    Nvme,
    Removable
}

public enum ScanType
{
    Quick,
    FullSystemAudit,
    Startup,
    Junk,
    Security,
    WindowsHealth
}

public enum IssueSeverity
{
    Info,
    Low,
    Medium,
    High,
    Critical
}

public enum AppTheme
{
    Dark,
    Light
}

public enum NavigationPage
{
    Dashboard,
    Scanner,
    JunkCleaner,
    StartupManager,
    ProcessManager,
    Applications,
    SecurityCenter,
    WindowsRepair,
    Optimization,
    Recovery,
    AiAssistant,
    Settings
}
