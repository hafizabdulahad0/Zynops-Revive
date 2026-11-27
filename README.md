<h1 align="center">ZynOps Revive</h1>

<p align="center">
  <strong>Windows PC Health, Cleanup, Repair, Security &amp; Performance Optimization Suite</strong><br/>
  <em>Make Every Windows PC Feel Faster.</em>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11%20(x64)-0078D6?logo=windows&logoColor=white" alt="Platform" />
  <img src="https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white" alt=".NET 9" />
  <img src="https://img.shields.io/badge/UI-WPF-68217A?logo=xaml&logoColor=white" alt="WPF" />
  <img src="https://img.shields.io/badge/architecture-MVVM%20%2B%20DI-10B981" alt="Architecture" />
  <img src="https://img.shields.io/badge/tests-124%20passing-10B981" alt="Tests" />
</p>

---

## Screenshots

### PC Health Dashboard (Dark Mode)
![ZynOps Revive Dashboard — Dark Mode](assets/screenshots/dashboard-dark.png)

### PC Health Dashboard (Light Mode)
![ZynOps Revive Dashboard — Light Mode](assets/screenshots/dashboard-light.png)

### Hardware-Aware Optimization & Windows 11 Readiness
![ZynOps Revive Optimization & Compatibility](assets/screenshots/optimization-dark.png)

### Smart PC Scanner
![ZynOps Revive Smart PC Scanner](assets/screenshots/scanner-dark.png)

---

## Overview

**ZynOps Revive** is a lightweight, offline-first, safety-first Windows desktop maintenance and optimization suite built with **C# 13**, **.NET 9**, and **WPF**. It inspects real hardware and OS telemetry via WMI and Win32 APIs, diagnoses performance bottlenecks, safely cleans verified junk, manages startup items, processes, and services, integrates with Microsoft Defender, and provides hardware-aware optimization with configuration snapshots and rollback.

### Core Principles
- **Real Telemetry Only** — Never displays hardcoded or simulated scan results.
- **Safety-First Operations** — Runs as a standard user by default, uses strict allowlists for cleanup and repair commands (`sfc.exe`, `dism.exe`), and never disables Microsoft Defender, Windows Firewall, Windows Update, or the page file.
- **Hardware-Aware Intelligence** — Automatically classifies systems into `LowEnd`, `Balanced`, or `HighPerformance` tiers and tailors recommendations accordingly.
- **Offline-First & Lightweight** — Zero cloud dependencies; local SQLite (`WAL` mode) and Serilog diagnostics.

---

## Implemented Modules

| # | Module | Capabilities |
|---|--------|--------------|
| 1 | **PC Health Dashboard** | Live CPU, RAM, system drive, process count, uptime, hardware specs, and health score. |
| 2 | **Smart PC Scanner** | `Quick`, `FullSystemAudit`, `Startup`, `Junk`, `Security`, and `WindowsHealth` scans with progress & cancellation. |
| 3 | **Smart Junk Cleaner** | Scans allowlisted temp/cache/crash dump paths with hard-blocked protected directories (`WinSxS`, `DriverStore`, `System32`, `Documents`, `Desktop`, `.git`, `.ssh`). |
| 4 | **Startup Manager** | Inspects Registry `Run`/`RunOnce` & Startup folders with publisher/signature status and non-destructive `StartupApproved` toggling. |
| 5 | **Process Manager** | Live process analysis with publisher, digital signature, memory usage, search, and protected OS process safeguards. |
| 6 | **Applications & Services** | Installed software inventory with official uninstaller launch + Windows Service classification (`EssentialWindows`, `Driver`, `Optional`, `ThirdParty`). |
| 7 | **Security & Malware Center** | Microsoft Defender WMI status, Quick Scan trigger, and SHA-256 / Authenticode file inspection. |
| 8 | **Windows Repair Center** | Guided, allowlisted `sfc.exe` and `dism.exe` diagnostics with elevation checks and streaming output. |
| 9 | **Optimization & Update Readiness** | Hardware-tier recommendations (with reason, risk & rollback) plus Windows 10 EOS/ESU and Windows 11 TPM 2.0 / Secure Boot checks. |
| 10 | **Recovery & Rollback Center** | SQLite `ConfigurationSnapshots` tracking and one-click database backup. |
| 11 | **AI PC Assistant** | Offline-capable diagnostic Q&A citing real live hardware/OS evidence without executing arbitrary commands. |
| 12 | **Settings & Audit Log** | Light/Dark theme persistence and local SQLite `OperationAuditLog` viewer. |

---

## Installation & Setup

### Option 1: Windows Setup Installer (Recommended)
Run the release build & Inno Setup packager to generate `installer/Output/ZynOps-Revive-Setup-1.0.0.exe`:

```powershell
.\scripts\build-release.ps1
```

The installer packages a self-contained `win-x64` build (no separate .NET runtime required), installs per-user into `%LocalAppData%\Programs\ZynOps Revive`, and creates Start Menu, Desktop, and Uninstaller entries.

### Option 2: Build & Run from Source
**Prerequisites:** Windows 10 (1903+) or Windows 11 (x64), [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```powershell
dotnet restore ZynOps.Revive.sln
dotnet build ZynOps.Revive.sln -c Release
dotnet test ZynOps.Revive.sln -c Release
dotnet run --project src/ZynOps.Revive.App/ZynOps.Revive.App.csproj
```

---

## Solution Structure

```text
ZynOps.Revive.sln
├── src/
│   ├── ZynOps.Revive.App                 # WPF UI, Views, ViewModels, Themes, DI composition
│   ├── ZynOps.Revive.Core                # Domain models, enums, interfaces, classifiers
│   ├── ZynOps.Revive.Infrastructure      # SQLite persistence, Serilog, AuditLogger, Elevation
│   ├── ZynOps.Revive.HardwareDetection   # WMI / Win32 CPU, RAM, GPU, Storage, OS detection
│   ├── ZynOps.Revive.SystemScanner       # Multi-mode system scanning engine
│   ├── ZynOps.Revive.CleanupEngine       # Allowlisted junk discovery & safe deletion
│   ├── ZynOps.Revive.StartupManager      # Startup entries & installed applications
│   ├── ZynOps.Revive.ProcessManager      # Process inspection & protected OS guards
│   ├── ZynOps.Revive.ServiceManager      # Windows Service inventory & classification
│   ├── ZynOps.Revive.SecurityEngine      # Defender status & SHA-256 / Authenticode inspection
│   ├── ZynOps.Revive.RepairEngine        # Allowlisted SFC / DISM diagnostics
│   ├── ZynOps.Revive.OptimizationEngine  # Hardware-tier recommendations
│   ├── ZynOps.Revive.RecoveryEngine      # Configuration snapshots & rollback tracking
│   └── ZynOps.Revive.UpdateManager       # Win10/11 compatibility & offline AI assistant
├── tests/
│   ├── ZynOps.Revive.UnitTests           # 122 unit tests (xUnit, FluentAssertions, NSubstitute)
│   └── ZynOps.Revive.IntegrationTests    # 2 integration tests (SQLite + live Windows hardware)
├── installer/                            # Inno Setup script (ZynOpsRevive.iss)
├── scripts/                              # Release & installer build script (build-release.ps1)
├── assets/screenshots/                   # Application screenshots
└── docs/                                 # Architecture, Security, DB, Roadmap, Compatibility
```

---

## Documentation
- [Product Requirements](docs/PRODUCT_REQUIREMENTS.md)
- [System Architecture](docs/SYSTEM_ARCHITECTURE.md)
- [Security Architecture](docs/SECURITY_ARCHITECTURE.md)
- [Database Design](docs/DATABASE_DESIGN.md)
- [Windows Compatibility](docs/WINDOWS_COMPATIBILITY.md)
- [Product Roadmap](docs/PRODUCT_ROADMAP.md)
- [Development Log](docs/DEVELOPMENT_LOG.md)
