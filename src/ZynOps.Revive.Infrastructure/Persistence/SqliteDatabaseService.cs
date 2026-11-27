using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.Infrastructure.Persistence;

public sealed class SqliteDatabaseService : IDatabaseService
{
    private readonly ILogger<SqliteDatabaseService> _logger;
    private readonly string _connectionString;

    public string DatabasePath { get; }

    public SqliteDatabaseService(ILogger<SqliteDatabaseService> logger, string? databasePath = null)
    {
        _logger = logger;
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZynOpsRevive");
        Directory.CreateDirectory(baseDir);

        DatabasePath = databasePath ?? Path.Combine(baseDir, "revive.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA foreign_keys = ON;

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

            INSERT OR IGNORE INTO SchemaVersion (Version, AppliedAt, Description)
            VALUES (1, datetime('now'), 'Initial ZynOps Revive schema');
            """;

        await cmd.ExecuteNonQueryAsync(ct);
        _logger.LogInformation("SQLite database initialized at {DatabasePath}", DatabasePath);
    }

    public async Task<string?> GetSettingAsync(string key, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = $key;";
        cmd.Parameters.AddWithValue("$key", key);

        var result = await cmd.ExecuteScalarAsync(ct);
        return result?.ToString();
    }

    public async Task SetSettingAsync(string key, string value, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AppSettings (Key, Value, UpdatedAt)
            VALUES ($key, $val, $now)
            ON CONFLICT(Key) DO UPDATE SET Value = $val, UpdatedAt = $now;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$val", value);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));

        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task SaveHardwareSnapshotAsync(HardwareProfile profile, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO HardwareSnapshots (CapturedAt, CpuName, TotalRamMb, OsVersion, HardwareTier, DataJson)
            VALUES ($capturedAt, $cpuName, $ramMb, $osVer, $tier, $json);
            """;
        cmd.Parameters.AddWithValue("$capturedAt", profile.CapturedAt.ToString("O"));
        cmd.Parameters.AddWithValue("$cpuName", profile.Cpu.Name);
        cmd.Parameters.AddWithValue("$ramMb", (long)(profile.Memory.TotalBytes / (1024 * 1024)));
        cmd.Parameters.AddWithValue("$osVer", $"{profile.WindowsOs.EditionName} ({profile.WindowsOs.BuildNumber})");
        cmd.Parameters.AddWithValue("$tier", profile.Tier.ToString());
        cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(profile));

        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<DateTimeOffset?> GetLastScanTimestampAsync(CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT CompletedAt FROM ScanHistory WHERE CompletedAt IS NOT NULL ORDER BY Id DESC LIMIT 1;";
        var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        if (result is string s && DateTimeOffset.TryParse(s, out var parsed))
            return parsed;

        return null;
    }

    public async Task SaveScanSummaryAsync(ScanSummary summary, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = (SqliteTransaction)tx;
        cmd.CommandText = """
            INSERT INTO ScanHistory (ScanType, StartedAt, CompletedAt, Status, IssuesFound, Summary)
            VALUES ($type, $start, $end, $status, $count, $summary);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$type", summary.ScanType.ToString());
        cmd.Parameters.AddWithValue("$start", summary.StartedAt.ToString("O"));
        cmd.Parameters.AddWithValue("$end", summary.CompletedAt.ToString("O"));
        cmd.Parameters.AddWithValue("$status", summary.Status);
        cmd.Parameters.AddWithValue("$count", summary.Issues.Count);
        cmd.Parameters.AddWithValue("$summary", $"{summary.Issues.Count} issue(s) identified");

        var scanId = (long)(await cmd.ExecuteScalarAsync(ct) ?? 0L);

        foreach (var issue in summary.Issues)
        {
            await using var itemCmd = conn.CreateCommand();
            itemCmd.Transaction = (SqliteTransaction)tx;
            itemCmd.CommandText = """
                INSERT INTO ScanResults (ScanHistoryId, Category, ItemName, Description, Severity, Recommendation)
                VALUES ($scanId, $cat, $title, $desc, $sev, $rec);
                """;
            itemCmd.Parameters.AddWithValue("$scanId", scanId);
            itemCmd.Parameters.AddWithValue("$cat", issue.Category);
            itemCmd.Parameters.AddWithValue("$title", issue.Title);
            itemCmd.Parameters.AddWithValue("$desc", issue.Description);
            itemCmd.Parameters.AddWithValue("$sev", issue.Severity.ToString());
            itemCmd.Parameters.AddWithValue("$rec", issue.Recommendation);
            await itemCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    public async Task BackupDatabaseAsync(string destinationPath, CancellationToken ct = default)
    {
        await using var source = new SqliteConnection(_connectionString);
        await source.OpenAsync(ct);

        var destConnStr = new SqliteConnectionStringBuilder { DataSource = destinationPath }.ToString();
        await using var destination = new SqliteConnection(destConnStr);
        await destination.OpenAsync(ct);

        source.BackupDatabase(destination);
        _logger.LogInformation("Database backed up to {DestinationPath}", destinationPath);
    }

    internal string GetConnectionString() => _connectionString;
}
