using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.App.Services;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;

namespace ZynOps.Revive.App.ViewModels;

public sealed record NavItem(NavigationPage Page, string Title, string IconGlyph);

public partial class MainViewModel : ObservableObject
{
    private readonly ThemeService _themeService;
    private readonly IDatabaseService _db;
    private readonly DashboardViewModel _dashboardVm;
    private readonly ScannerViewModel _scannerVm;
    private readonly JunkCleanerViewModel _junkCleanerVm;
    private readonly StartupManagerViewModel _startupVm;
    private readonly ProcessManagerViewModel _processVm;
    private readonly ApplicationsViewModel _applicationsVm;
    private readonly SecurityCenterViewModel _securityVm;
    private readonly WindowsRepairViewModel _repairVm;
    private readonly OptimizationViewModel _optimizationVm;
    private readonly RecoveryViewModel _recoveryVm;
    private readonly AiAssistantViewModel _aiVm;
    private readonly SettingsViewModel _settingsVm;

    [ObservableProperty] private ObservableObject _currentViewModel;
    [ObservableProperty] private NavItem _selectedNavItem;
    [ObservableProperty] private string _themeToggleLabel = "Light Mode";
    [ObservableProperty] private string _privilegeBadgeText;

    public ObservableCollection<NavItem> NavigationItems { get; } =
    [
        new(NavigationPage.Dashboard, "Dashboard", "\uE80F"),
        new(NavigationPage.Scanner, "PC Scanner", "\uE721"),
        new(NavigationPage.JunkCleaner, "Junk Cleaner", "\uE74D"),
        new(NavigationPage.StartupManager, "Startup Manager", "\uE7E8"),
        new(NavigationPage.ProcessManager, "Process Manager", "\uE9D9"),
        new(NavigationPage.Applications, "Applications", "\uE71D"),
        new(NavigationPage.SecurityCenter, "Security Center", "\uE83D"),
        new(NavigationPage.WindowsRepair, "Windows Repair", "\uE90F"),
        new(NavigationPage.Optimization, "Optimization", "\uE945"),
        new(NavigationPage.Recovery, "Recovery", "\uE777"),
        new(NavigationPage.AiAssistant, "AI Assistant", "\uE99A"),
        new(NavigationPage.Settings, "Settings", "\uE713"),
    ];

    public MainViewModel(
        ThemeService themeService,
        IDatabaseService db,
        IElevationService elevationService,
        DashboardViewModel dashboardVm,
        ScannerViewModel scannerVm,
        JunkCleanerViewModel junkCleanerVm,
        StartupManagerViewModel startupVm,
        ProcessManagerViewModel processVm,
        ApplicationsViewModel applicationsVm,
        SecurityCenterViewModel securityVm,
        WindowsRepairViewModel repairVm,
        OptimizationViewModel optimizationVm,
        RecoveryViewModel recoveryVm,
        AiAssistantViewModel aiVm,
        SettingsViewModel settingsVm)
    {
        _themeService = themeService;
        _db = db;
        _dashboardVm = dashboardVm;
        _scannerVm = scannerVm;
        _junkCleanerVm = junkCleanerVm;
        _startupVm = startupVm;
        _processVm = processVm;
        _applicationsVm = applicationsVm;
        _securityVm = securityVm;
        _repairVm = repairVm;
        _optimizationVm = optimizationVm;
        _recoveryVm = recoveryVm;
        _aiVm = aiVm;
        _settingsVm = settingsVm;

        _privilegeBadgeText = elevationService.IsElevated ? "Administrator" : "Standard User";
        _selectedNavItem = NavigationItems[0];
        _currentViewModel = _dashboardVm;
    }

    partial void OnSelectedNavItemChanged(NavItem value)
    {
        if (value is null) return;
        CurrentViewModel = value.Page switch
        {
            NavigationPage.Dashboard => _dashboardVm,
            NavigationPage.Scanner => _scannerVm,
            NavigationPage.JunkCleaner => _junkCleanerVm,
            NavigationPage.StartupManager => _startupVm,
            NavigationPage.ProcessManager => _processVm,
            NavigationPage.Applications => _applicationsVm,
            NavigationPage.SecurityCenter => _securityVm,
            NavigationPage.WindowsRepair => _repairVm,
            NavigationPage.Optimization => _optimizationVm,
            NavigationPage.Recovery => _recoveryVm,
            NavigationPage.AiAssistant => _aiVm,
            NavigationPage.Settings => _settingsVm,
            _ => _dashboardVm
        };

        switch (value.Page)
        {
            case NavigationPage.StartupManager when _startupVm.StartupEntries.Count == 0:
                _ = _startupVm.LoadAsync();
                break;
            case NavigationPage.ProcessManager when _processVm.Processes.Count == 0:
                _ = _processVm.LoadAsync();
                break;
            case NavigationPage.Applications when _applicationsVm.Applications.Count == 0:
                _ = _applicationsVm.LoadAsync();
                break;
            case NavigationPage.SecurityCenter:
                _ = _securityVm.LoadAsync();
                break;
            case NavigationPage.Optimization when _optimizationVm.Recommendations.Count == 0:
                _ = _optimizationVm.LoadAsync();
                break;
            case NavigationPage.Recovery:
                _ = _recoveryVm.LoadAsync();
                break;
            case NavigationPage.Settings:
                _ = _settingsVm.LoadLogsAsync();
                break;
        }
    }

    [RelayCommand]
    private void NavigateTo(NavItem item) => SelectedNavItem = item;

    [RelayCommand]
    private async Task ToggleThemeAsync()
    {
        var next = _themeService.CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        _themeService.ApplyTheme(next);
        ThemeToggleLabel = next == AppTheme.Dark ? "Light Mode" : "Dark Mode";
        await _db.SetSettingAsync("AppTheme", next.ToString());
    }
}
