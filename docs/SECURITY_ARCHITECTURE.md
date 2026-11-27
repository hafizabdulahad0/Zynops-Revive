# Security Architecture — ZynOps Revive

## 1. Security Philosophy
ZynOps Revive interacts with sensitive Windows subsystems (registry, services, files, processes, Defender). Every design decision follows **Least Privilege**, **Explicit Approval**, **Strict Allowlisting**, and **Full Auditability**.

## 2. Privilege & Execution Model
- **Default Non-Elevated UI:** The main WPF process runs as a standard user (`asInvoker`).
- **On-Demand Elevation:** Operations requiring administrator rights (e.g., SFC, DISM, HKLM service/startup changes) trigger an explicit UAC prompt via `IElevationService` for that specific operation only.
- **No Persistent Elevated Service:** No background Windows service runs permanently with `SYSTEM` privileges.

## 3. Command & Script Execution Guardrails
- **No Arbitrary Shell Execution:** No `cmd.exe /c <user-or-ai-string>` or unrestricted PowerShell execution.
- **Command Allowlist:** Only predefined system executables (`sfc.exe`, `dism.exe`, `chkdsk.exe`, `MpCmdRun.exe`) with strictly validated, parameterized arguments are permitted.
- **AI Assistant Isolation:** If enabled in Phase 11, the AI receives structured diagnostic JSON only and can only propose predefined, user-approved application actions.

## 4. File System & Registry Boundaries
- **Cleanup Allowlist:** Only verified temporary/cache paths (`%TEMP%`, `C:\Windows\Temp`, browser cache folders, Recycle Bin, crash dumps).
- **Protected Paths (Hard-Blocked):** `WinSxS`, `DriverStore`, `System32`, `SysWOW64`, user `Documents`, `Pictures`, `Desktop`, `Videos`, source code repositories, and credential stores are never targeted.
- **Registry Safety:** Only documented keys (e.g., `Run`, `RunOnce`, documented service start types) are modified, and original values are always persisted in `ConfigurationSnapshots` before modification.

## 5. Windows Protection Integrity
ZynOps Revive will **never** disable Microsoft Defender, Windows Firewall, Windows Update, UAC, or page files, nor bypass Windows 11 hardware compatibility checks.

## 6. Local Data & Privacy
- All scan results, snapshots, and audit logs remain 100% local in `%LocalAppData%\ZynOpsRevive\revive.db`.
- Zero personal file contents are collected or transmitted.
