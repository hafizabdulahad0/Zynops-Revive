# Product Requirements Document — ZynOps Revive

**Product Name:** ZynOps Revive  
**Tagline:** *"Make Every Windows PC Feel Faster."*  
**Category:** Windows PC Health, Maintenance, Security & Performance Optimization Suite  
**Target Platforms:** Windows 10 (1903+ / Build 18362+) & Windows 11 (x64)  
**Technology:** C# 13, .NET 9, WPF, SQLite, Windows APIs / WMI  

---

## 1. Product Vision & Objectives

ZynOps Revive is a lightweight, local-first, safety-first Windows desktop application that inspects a PC's real hardware and OS state, diagnoses bottlenecks, safely cleans verified junk, manages startup items and services, integrates with Microsoft Defender, and applies hardware-aware optimizations with full rollback support.

**Core Principles:**
- **Real Data Only:** Never display hardcoded, simulated, or fake scan results in production.
- **Hardware-Aware Intelligence:** Tailor recommendations to the PC's actual hardware tier (Low-End, Balanced, High-Performance).
- **Safety-First Operations:** Least-privilege execution (standard user by default), explicit UAC elevation only when needed, configuration snapshots before any system change, and full rollback support.
- **Lightweight Footprint:** Minimal idle CPU (<1%) and RAM (<50 MB), no persistent background bloat.
- **Offline-First:** Core functionality works 100% offline without cloud dependencies.

---

## 2. Target Users

1. **Low-End / Older PC Users (4GB–8GB RAM, HDD or entry SSD):** Need startup reduction, background trim, and safe cleanup without breaking Windows.
2. **Mainstream Consumer PC Users (8GB–16GB RAM):** Need routine maintenance, junk cleanup, app/startup hygiene, and update/security visibility.
3. **High-Performance / Gaming PC Users (16GB+ RAM, dedicated GPU, NVMe):** Need bottleneck diagnostics, power/background tuning, and telemetry-free monitoring.
4. **Troubleshooting Users:** Experiencing slow boot, high CPU/RAM usage, unexpected app launches, or system file corruption.

---

## 3. Core Product Modules

| ID | Module | Primary Purpose | Phase |
|----|--------|----------------|-------|
| M01 | **PC Health Dashboard** | Real-time CPU, RAM, GPU, disk, Windows version, health summary, and Scan My PC entry point | Phase 1–2 |
| M02 | **Smart PC Scanner** | Quick, Full, Startup, Junk, Security, and Windows Health scans with progress & cancellation | Phase 3 |
| M03 | **Smart Junk Cleaner** | Safe identification, preview, risk rating, and removal of temp files, caches, and Recycle Bin | Phase 4 |
| M04 | **Startup Manager** | Detect Registry Run/RunOnce, Startup folders, Scheduled Tasks; enable/disable/restore | Phase 5 |
| M05 | **Process Manager** | Live process analysis (PID, path, publisher, signature, CPU/RAM/disk, parent) | Phase 3 |
| M06 | **Windows Service Manager** | Inventory & classify services (Essential, Driver, Third-Party, Optional) with rollback | Phase 5 |
| M07 | **Application Manager** | Installed software inventory, duplicate/PUP flagging, official uninstaller launch | Phase 5 |
| M08 | **Security & Malware Center** | Microsoft Defender status, threat history, scan orchestration, hash & signature checks | Phase 6 |
| M09 | **Windows Repair Center** | Guided SFC, DISM, disk health, reliability & Event Viewer diagnostics | Phase 7 |
| M10 | **Hardware Detection Engine** | Real CPU, RAM, GPU, SSD/HDD, motherboard, and Windows edition/build detection | Phase 2 |
| M11 | **Optimization Engine** | Low-End, Balanced, and High-Performance profiles with risk, reason, and rollback | Phase 8 |
| M12 | **Windows Update & Upgrade Assistant** | Win10 EOS/ESU awareness, Win11 hardware compatibility (TPM 2.0, Secure Boot, CPU, RAM, Storage) | Phase 10 |
| M13 | **Recovery & Rollback Center** | Configuration snapshots, restore points, operation history, one-click revert | Phase 9 |
| M14 | **AI PC Assistant** | Optional structured-diagnostic Q&A; never executes arbitrary commands | Phase 11 |

---

## 4. Non-Functional Requirements

- **Performance:** Idle CPU < 1%; idle RAM < 60 MB; async non-blocking UI; cancellable scans.
- **Security:** Standard user by default; whitelisted command execution; no arbitrary PowerShell/shell execution; protected OS paths never touched; audit logging in SQLite.
- **Accessibility & UX:** Light and Dark themes, keyboard navigation, clear loading/empty/error states, confirmation dialogs for all destructive actions.
- **Maintainability:** Modular clean architecture with interfaces for all OS interactions so unit/integration tests run safely without modifying the host OS.
