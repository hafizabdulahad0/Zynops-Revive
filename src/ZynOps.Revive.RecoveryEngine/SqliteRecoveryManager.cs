using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Infrastructure.Persistence;

namespace ZynOps.Revive.RecoveryEngine;

/// <summary>
/// Persists configuration snapshots in SQLite so destructive or tuning operations
/// can be audited and tracked for rollback.
/// </summary>
public sealed class SqliteRecoveryManager : IRecoveryManager
{
    private readonly string _connectionString;
    private readonly IAuditLogger _auditLogger;
    private readonly ILogger<SqliteRecoveryManager> _logger;

    public SqliteRecoveryManager(
        SqliteDatabaseService databaseService,
        IAuditLogger auditLogger,
        ILogger<SqliteRecoveryManager> logger)
    {
        ArgumentNullException.ThrowIfNull(databaseService);
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseService.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public async Task<long> CreateSnapshotAsync(
        string operationType,
        string moduleName,
        string description,
        string originalConfigJson,
        string newConfigJson,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationType);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleName);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await EnsureSchemaAsync(conn, ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ConfigurationSnapshots (
                CreatedAt,
                OperationType,
                ModuleName,
                Description,
                OriginalConfigJson,
                NewConfigJson,
                IsRestored,
                RestoredAt
            )
            VALUES ($createdAt, $opType, $module, $desc, $origJson, $newJson, 0, NULL);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$createdAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$opType", operationType);
        cmd.Parameters.AddWithValue("$module", moduleName);
        cmd.Parameters.AddWithValue("$desc", description ?? string.Empty);
        cmd.Parameters.AddWithValue("$origJson", originalConfigJson ?? string.Empty);
        cmd.Parameters.AddWithValue("$newJson", newConfigJson ?? string.Empty);

        var snapshotId = (long)(await cmd.ExecuteScalarAsync(ct) ?? 0L);

        _logger.LogInformation(
            "Created configuration snapshot {SnapshotId} for {ModuleName} ({OperationType}).",
            snapshotId,
            moduleName,
            operationType);

        await _auditLogger.LogOperationAsync(
            "RecoveryEngine",
            "CreateSnapshot",
            $"Snapshot #{snapshotId} created for {moduleName}/{operationType}: {description}",
            "Success",
            ct);

        return snapshotId;
    }

    public async Task<IReadOnlyList<ConfigurationSnapshot>> GetSnapshotsAsync(CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await EnsureSchemaAsync(conn, ct);

        var snapshots = new List<ConfigurationSnapshot>();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, CreatedAt, OperationType, ModuleName, Description, OriginalConfigJson, NewConfigJson, IsRestored, RestoredAt
            FROM ConfigurationSnapshots
            ORDER BY Id DESC;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var createdAt = DateTimeOffset.TryParse(reader.GetString(1), out var parsedCreated)
                ? parsedCreated
                : DateTimeOffset.MinValue;

            DateTimeOffset? restoredAt = null;
            if (!reader.IsDBNull(8) && DateTimeOffset.TryParse(reader.GetString(8), out var parsedRestored))
            {
                restoredAt = parsedRestored;
            }

            snapshots.Add(new ConfigurationSnapshot(
                Id: reader.GetInt64(0),
                CreatedAt: createdAt,
                OperationType: reader.GetString(2),
                ModuleName: reader.GetString(3),
                Description: reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                OriginalConfigJson: reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                NewConfigJson: reader.IsDBNull(6) ? string.Empty : reader.GetString(6),
                IsRestored: reader.GetInt64(7) != 0,
                RestoredAt: restoredAt));
        }

        return snapshots;
    }

    public async Task<bool> MarkSnapshotRestoredAsync(long snapshotId, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await EnsureSchemaAsync(conn, ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE ConfigurationSnapshots
            SET IsRestored = 1, RestoredAt = $restoredAt
            WHERE Id = $id AND IsRestored = 0;
            """;
        cmd.Parameters.AddWithValue("$restoredAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", snapshotId);

        int rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        bool restored = rowsAffected > 0;

        await _auditLogger.LogOperationAsync(
            "RecoveryEngine",
            "MarkSnapshotRestored",
            $"Snapshot #{snapshotId} restore status update",
            restored ? "Success" : "NotFoundOrAlreadyRestored",
            ct);

        if (restored)
        {
            _logger.LogInformation("Marked configuration snapshot {SnapshotId} as restored.", snapshotId);
        }
        else
        {
            _logger.LogWarning("Snapshot {SnapshotId} was not found or already restored.", snapshotId);
        }

        return restored;
    }

    private static async Task EnsureSchemaAsync(SqliteConnection conn, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS ConfigurationSnapshots (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                CreatedAt TEXT NOT NULL,
                OperationType TEXT NOT NULL,
                ModuleName TEXT NOT NULL,
                Description TEXT,
                OriginalConfigJson TEXT,
                NewConfigJson TEXT,
                IsRestored INTEGER NOT NULL DEFAULT 0,
                RestoredAt TEXT
            );

            CREATE INDEX IF NOT EXISTS IX_ConfigurationSnapshots_CreatedAt
                ON ConfigurationSnapshots(CreatedAt);
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
