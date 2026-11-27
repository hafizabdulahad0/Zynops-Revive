# Database Design — ZynOps Revive

**Engine:** SQLite (`Microsoft.Data.Sqlite`)  
**Location:** `%LocalAppData%\ZynOpsRevive\revive.db`  
**Journal Mode:** `WAL` (Write-Ahead Logging for concurrency & crash resilience)

## Schema Tables

```sql
CREATE TABLE IF NOT EXISTS SchemaVersion (
    Version INTEGER PRIMARY KEY,
    AppliedAt TEXT NOT NULL,
    Description TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS AppSettings (
    Key TEXT PRIMARY KEY,
    Value TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS HardwareSnapshots (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CapturedAt TEXT NOT NULL,
    CpuName TEXT NOT NULL,
    TotalRamMb INTEGER NOT NULL,
    OsVersion TEXT NOT NULL,
    HardwareTier TEXT NOT NULL,
    DataJson TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS ScanHistory (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ScanType TEXT NOT NULL,
    StartedAt TEXT NOT NULL,
    CompletedAt TEXT,
    Status TEXT NOT NULL,
    IssuesFound INTEGER NOT NULL DEFAULT 0,
    Summary TEXT
);

CREATE TABLE IF NOT EXISTS ScanResults (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ScanHistoryId INTEGER NOT NULL,
    Category TEXT NOT NULL,
    ItemName TEXT NOT NULL,
    Description TEXT NOT NULL,
    Severity TEXT NOT NULL,
    Recommendation TEXT,
    DataJson TEXT,
    FOREIGN KEY (ScanHistoryId) REFERENCES ScanHistory(Id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS CleanupHistory (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ExecutedAt TEXT NOT NULL,
    TotalFilesRemoved INTEGER NOT NULL,
    TotalBytesRecovered INTEGER NOT NULL,
    Status TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS CleanupItems (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CleanupHistoryId INTEGER NOT NULL,
    FilePath TEXT NOT NULL,
    FileSize INTEGER NOT NULL,
    Category TEXT NOT NULL,
    Status TEXT NOT NULL,
    ErrorMessage TEXT,
    FOREIGN KEY (CleanupHistoryId) REFERENCES CleanupHistory(Id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS ConfigurationSnapshots (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedAt TEXT NOT NULL,
    OperationType TEXT NOT NULL,
    ModuleName TEXT NOT NULL,
    Description TEXT NOT NULL,
    OriginalConfigJson TEXT NOT NULL,
    NewConfigJson TEXT NOT NULL,
    IsRestored INTEGER NOT NULL DEFAULT 0,
    RestoredAt TEXT
);

CREATE TABLE IF NOT EXISTS OptimizationHistory (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AppliedAt TEXT NOT NULL,
    Profile TEXT NOT NULL,
    ChangesAppliedJson TEXT NOT NULL,
    IsReverted INTEGER NOT NULL DEFAULT 0,
    RevertedAt TEXT
);

CREATE TABLE IF NOT EXISTS OperationAuditLog (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Timestamp TEXT NOT NULL,
    Module TEXT NOT NULL,
    Operation TEXT NOT NULL,
    Details TEXT,
    Outcome TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_ScanResults_ScanHistoryId ON ScanResults(ScanHistoryId);
CREATE INDEX IF NOT EXISTS IX_OperationAuditLog_Timestamp ON OperationAuditLog(Timestamp);
CREATE INDEX IF NOT EXISTS IX_ConfigurationSnapshots_Module ON ConfigurationSnapshots(ModuleName, IsRestored);
```

## Retention & Backup
- `OperationAuditLog` and `ScanHistory`: 90-day default retention (configurable in Settings).
- `ConfigurationSnapshots`: Retained for 365 days or until explicitly purged after restoration.
- Database backup creates a timestamped copy using SQLite's online backup API (`SqliteConnection.BackupDatabase`).
