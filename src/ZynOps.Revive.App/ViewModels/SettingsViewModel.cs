using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.App.Services;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IDatabaseService _db;
    private readonly IAuditLogger _auditLogger;
    private readonly ThemeService _themeService;

    [ObservableProperty] private string _databasePath;
    [ObservableProperty] private string _currentThemeName;

    public ObservableCollection<AuditLogEntry> AuditLogs { get; } = [];

    public SettingsViewModel(IDatabaseService db, IAuditLogger auditLogger, ThemeService themeService)
    {
        _db = db;
        _auditLogger = auditLogger;
        _themeService = themeService;
        _databasePath = db.DatabasePath;
        _currentThemeName = themeService.CurrentTheme.ToString();
    }

    [RelayCommand]
    private async Task SwitchThemeAsync()
    {
        var next = _themeService.CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        _themeService.ApplyTheme(next);
        CurrentThemeName = next.ToString();
        await _db.SetSettingAsync("AppTheme", next.ToString());
        await _auditLogger.LogOperationAsync("Settings", "ThemeChanged", $"Switched to {next}", "Success");
        await LoadLogsAsync();
    }

    [RelayCommand]
    public async Task LoadLogsAsync()
    {
        var logs = await _auditLogger.GetRecentLogsAsync(50);
        AuditLogs.Clear();
        foreach (var entry in logs)
            AuditLogs.Add(entry);
    }
}
