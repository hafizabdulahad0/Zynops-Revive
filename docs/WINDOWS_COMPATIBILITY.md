# Windows Compatibility Matrix — ZynOps Revive

## 1. Supported Operating Systems
- **Windows 10:** Version 1903 (Build 18362) through 22H2 (Build 19045), x64.
- **Windows 11:** Version 21H2 (Build 22000) through 24H2+, x64.
- **.NET Runtime:** .NET 9 Desktop Runtime (`net9.0-windows`).

## 2. Module Compatibility Matrix

| Module | Win10 1903–21H1 | Win10 21H2–22H2 | Windows 11 (All) | Notes |
|--------|-----------------|-----------------|------------------|-------|
| M01 Dashboard & M10 Hardware | Full | Full | Full | Uses WMI (`Win32_*`) & Win32 `GlobalMemoryStatusEx` |
| M02 System Scanner | Full | Full | Full | Standard user read-only queries |
| M03 Junk Cleaner | Full | Full | Full | Some system temp paths require UAC |
| M04 Startup Manager | Full | Full | Full | HKCU works as user; HKLM requires UAC |
| M05 Process Manager | Full | Full | Full | Elevated processes show limited path info without UAC |
| M06 Service Manager | Full | Full | Full | Read-only as user; state changes require UAC |
| M07 Application Manager | Full | Full | Full | Uninstallers may prompt UAC |
| M08 Security Center | Full | Full | Full | Microsoft Defender WMI/PowerShell status |
| M09 Repair Center | Full | Full | Full | SFC/DISM require UAC |
| M11 Optimization Engine | Full | Full | Full | Tailored per hardware tier |
| M12 Update & Upgrade Assistant | Full | Full | Full | Detects Win10 EOS (Oct 2025) & ESU / Win11 TPM 2.0 + Secure Boot |
| M13 Recovery Center | Full | Full | Full | Restore points require UAC |

## 3. Windows 10 End-of-Support Handling
Windows 10 mainstream support ended in October 2025. ZynOps Revive detects the exact Windows 10 build/edition, informs the user clearly about security update status and Extended Security Updates (ESU) or official Windows 11 upgrade eligibility (TPM 2.0, Secure Boot, supported CPU, >= 4 GB RAM, >= 64 GB storage), and **never** bypasses Microsoft hardware requirements.
