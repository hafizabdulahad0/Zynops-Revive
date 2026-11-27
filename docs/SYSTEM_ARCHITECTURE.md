# System Architecture — ZynOps Revive

## 1. Architecture Decision Record (ADR)

### ADR-001: WPF over WinUI 3 for Desktop UI
- **Status:** Accepted
- **Context:** ZynOps Revive must run reliably across both Windows 10 (1903–22H2) and Windows 11 without requiring MSIX packaging or Windows App SDK runtime side-effects, and must support standard-user execution with selective UAC elevation.
- **Decision:** Use **WPF on .NET 9 (`net9.0-windows`)** with a custom modern Fluent-inspired design system (Light & Dark themes).
- **Consequences:**
  - Broad, consistent compatibility across all Windows 10 and Windows 11 builds.
  - Simple xcopy / single-folder or standard installer deployment (no MSIX sandbox restrictions on Win32/WMI/registry APIs).
  - Mature MVVM ecosystem (`CommunityToolkit.Mvvm`), hardware-accelerated rendering, and full control over custom styling.

### ADR-002: Modular Class-Library Architecture with Interface Abstractions
- **Status:** Accepted
- **Decision:** Split each domain engine into its own `.NET 9` class library (`ZynOps.Revive.*`) depending only on `ZynOps.Revive.Core` (models, interfaces, enums). `ZynOps.Revive.App` composes everything via `Microsoft.Extensions.DependencyInjection`.
- **Consequences:** Enables independent unit testing with `NSubstitute` mocks and prevents monolithic coupling.

### ADR-003: Local-First Storage with SQLite & Serilog
- **Status:** Accepted
- **Decision:** Use `Microsoft.Data.Sqlite` for local state, scan history, snapshots, and audit logs, and `Serilog` for structured rolling file logs under `%LocalAppData%\ZynOpsRevive\`.

---

## 2. Solution Structure

```
ZynOps.Revive.sln
├── src/
│   ├── ZynOps.Revive.App                 # WPF UI, Views, ViewModels, Themes, DI composition
│   ├── ZynOps.Revive.Core                # Shared Models, Interfaces, Enums, Security/Validation helpers
│   ├── ZynOps.Revive.Infrastructure      # SQLite persistence, Serilog logging, Settings, AuditLogger
│   ├── ZynOps.Revive.HardwareDetection   # WMI / Win32 CPU, RAM, GPU, Storage, Motherboard, OS detection
│   ├── ZynOps.Revive.SystemScanner       # Orchestrated Quick/Full/Health scans
│   ├── ZynOps.Revive.CleanupEngine       # Safe junk discovery & deletion
│   ├── ZynOps.Revive.StartupManager      # Registry Run, Startup folders, Scheduled Tasks
│   ├── ZynOps.Revive.ProcessManager      # Running process inspection
│   ├── ZynOps.Revive.ServiceManager      # Windows Service inventory & safe state changes
│   ├── ZynOps.Revive.SecurityEngine      # Microsoft Defender integration & file verification
│   ├── ZynOps.Revive.RepairEngine        # Guided SFC, DISM, Windows diagnostics
│   ├── ZynOps.Revive.OptimizationEngine  # Low-End / Balanced / High-Performance profiles
│   ├── ZynOps.Revive.RecoveryEngine      # Configuration snapshots & rollback
│   └── ZynOps.Revive.UpdateManager       # Win10/11 version, ESU, Win11 compatibility checks
├── tests/
│   ├── ZynOps.Revive.UnitTests           # Fast isolated unit tests (xUnit, FluentAssertions, NSubstitute)
│   └── ZynOps.Revive.IntegrationTests    # SQLite & non-destructive Windows API integration tests
└── docs/                                 # Product, Architecture, Security, DB, Roadmap, Compatibility
```

---

## 3. Data Flow

1. **Startup:** `App.xaml.cs` initializes Serilog, builds the DI container, runs SQLite schema initialization/migrations, and opens `MainWindow`.
2. **Dashboard:** `DashboardViewModel` invokes `IHardwareDetector.GetFullHardwareProfileAsync()` and `IHardwareDetector.GetLiveUsageAsync()` (CPU %, RAM used/available, Disk free/used) using real WMI/Win32 APIs and `PerformanceCounter`/Win32 `GlobalMemoryStatusEx`.
3. **Mutating Operations (Future Phases):** UI -> Confirmation Dialog -> `IRecoveryManager.CreateSnapshotAsync()` -> Validated Engine Operation -> `IAuditLogger.LogOperationAsync()`.
