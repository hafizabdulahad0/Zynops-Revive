using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Infrastructure.Logging;
using ZynOps.Revive.Infrastructure.Persistence;

namespace ZynOps.Revive.IntegrationTests;

public sealed class SqliteDatabaseServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public SqliteDatabaseServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ZynOpsReviveTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "test_revive.db");
    }

    [Fact]
    public async Task DatabaseLifecycle_PersistsSettingsScansAndAuditLogs()
    {
        var db = new SqliteDatabaseService(NullLogger<SqliteDatabaseService>.Instance, _dbPath);
        await db.InitializeAsync();

        await db.SetSettingAsync("AppTheme", "Light");
        var theme = await db.GetSettingAsync("AppTheme");
        theme.Should().Be("Light");

        var scan = new ScanSummary(
            0,
            ScanType.Quick,
            DateTimeOffset.UtcNow.AddSeconds(-5),
            DateTimeOffset.UtcNow,
            "Completed",
            [new ScanIssue("Storage", "Test", "Desc", IssueSeverity.Low, "None")]);
        await db.SaveScanSummaryAsync(scan);

        var lastScan = await db.GetLastScanTimestampAsync();
        lastScan.Should().NotBeNull();

        var audit = new AuditLoggerService(db, NullLogger<AuditLoggerService>.Instance);
        await audit.LogOperationAsync("Test", "VerifyDb", "Integration test run", "Success");
        var logs = await audit.GetRecentLogsAsync(10);
        logs.Should().ContainSingle(l => l.Module == "Test" && l.Operation == "VerifyDb");

        var backupPath = Path.Combine(_tempDir, "backup.db");
        await db.BackupDatabaseAsync(backupPath);
        File.Exists(backupPath).Should().BeTrue();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }
}
