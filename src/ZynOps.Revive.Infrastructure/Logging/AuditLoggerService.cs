using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Infrastructure.Persistence;

namespace ZynOps.Revive.Infrastructure.Logging;

public sealed class AuditLoggerService : IAuditLogger
{
    private readonly SqliteDatabaseService _db;
    private readonly ILogger<AuditLoggerService> _logger;

    public AuditLoggerService(SqliteDatabaseService db, ILogger<AuditLoggerService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LogOperationAsync(string module, string operation, string details, string outcome, CancellationToken ct = default)
    {
        _logger.LogInformation("[Audit] {Module} | {Operation} | {Outcome} | {Details}", module, operation, outcome, details);

        try
        {
            await using var conn = new SqliteConnection(_db.GetConnectionString());
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO OperationAuditLog (Timestamp, Module, Operation, Details, Outcome)
                VALUES ($ts, $mod, $op, $det, $out);
                """;
            cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$mod", module);
            cmd.Parameters.AddWithValue("$op", operation);
            cmd.Parameters.AddWithValue("$det", details);
            cmd.Parameters.AddWithValue("$out", outcome);

            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist audit log entry to SQLite");
        }
    }

    public async Task<IReadOnlyList<AuditLogEntry>> GetRecentLogsAsync(int limit = 100, CancellationToken ct = default)
    {
        var entries = new List<AuditLogEntry>();
        await using var conn = new SqliteConnection(_db.GetConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Timestamp, Module, Operation, Details, Outcome FROM OperationAuditLog ORDER BY Id DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            entries.Add(new AuditLogEntry(
                reader.GetInt64(0),
                DateTimeOffset.TryParse(reader.GetString(1), out var ts) ? ts : DateTimeOffset.MinValue,
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                reader.GetString(5)));
        }

        return entries;
    }
}
