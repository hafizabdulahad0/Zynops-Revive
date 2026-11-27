# Product Roadmap — ZynOps Revive

**Status Legend:** `PLANNED` | `IN PROGRESS` | `IMPLEMENTED` | `TESTED` | `VERIFIED` | `BLOCKED`

| Phase | Name | Scope & Deliverables | Status |
|-------|------|----------------------|--------|
| **Phase 0** | Product Discovery & Planning | Environment audit, WPF vs WinUI 3 ADR, PRD, Architecture, Security, DB, Compatibility, Contracts | `VERIFIED` |
| **Phase 1** | Project Foundation | Modular `.NET 9` solution (14 `src` + 2 `tests`), WPF shell, Light/Dark design system, 12-item navigation, DI, Serilog, SQLite, xUnit foundation | `VERIFIED` |
| **Phase 2** | Hardware Detection | Real CPU, RAM, GPU, Storage (SSD/HDD/NVMe + free space), Motherboard, Windows edition/build, Hardware Tier classification, live CPU/RAM polling | `VERIFIED` |
| **Phase 3** | System Scanner & Process Manager | `WindowsSystemScanner` (Quick, Full, Startup, Junk, Security, Health) + `WindowsProcessAnalyzer` (real processes, publisher, signature, protected OS safeguards) | `VERIFIED` |
| **Phase 4** | Smart Junk Cleaner | `WindowsCleanupEngine` with allowlisted temp/cache roots, hard-blocked protected paths, preview, confirmation, and audit logging | `VERIFIED` |
| **Phase 5** | Startup, Service & App Manager | `WindowsStartupManager` (`StartupApproved` toggle), `WindowsApplicationManager` (official uninstallers), `WindowsServiceManager` (classification + safety notes) | `VERIFIED` |
| **Phase 6** | Security & Malware Center | `WindowsSecurityEngine` (Microsoft Defender WMI status, Quick Scan trigger, SHA-256 & Authenticode file inspection) | `VERIFIED` |
| **Phase 7** | Windows Repair Center | `WindowsRepairEngine` (strict allowlisted `sfc.exe` & `dism.exe` diagnostics, UAC elevation check, streaming output) | `VERIFIED` |
| **Phase 8** | Hardware-Aware Optimization | `HardwareAwareOptimizationEngine` (Low-End, Balanced, High-Performance recommendations with reason, risk & rollback) | `VERIFIED` |
| **Phase 9** | Recovery & Rollback Center | `SqliteRecoveryManager` (configuration snapshots, restore tracking, SQLite online backup) | `VERIFIED` |
| **Phase 10** | Windows Update & Upgrade Assistant | `WindowsUpdateAssessmentService` (Win10 EOS/ESU awareness, Win11 TPM 2.0, Secure Boot, RAM & storage checks) | `VERIFIED` |
| **Phase 11** | AI PC Assistant | `LocalDiagnosticAiAssistant` (offline-capable structured diagnostic Q&A citing real telemetry, no arbitrary command execution) | `VERIFIED` |
| **Phase 12** | Production Preparation | All 12 modules wired in WPF UI, 124/124 automated tests passing, 0 build warnings/errors; installer & code signing pending distribution | `IMPLEMENTED` |
