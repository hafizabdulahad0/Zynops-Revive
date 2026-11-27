using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.App.ViewModels;

public sealed record AppDisplayItem(
    InstalledApplication Raw,
    string SizeFormatted)
{
    public string Name => Raw.Name;
    public string Version => Raw.Version;
    public string Publisher => Raw.Publisher;
    public string InstallLocation => Raw.InstallLocation;
    public bool HasUninstaller => !string.IsNullOrWhiteSpace(Raw.UninstallCommand);
}

public partial class ApplicationsViewModel : ObservableObject
{
    private readonly IApplicationManager _appManager;
    private readonly IServiceManager _serviceManager;
    private List<AppDisplayItem> _allApps = [];
    private List<WindowsServiceInfo> _allServices = [];

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _statusText = "Ready.";

    public ObservableCollection<AppDisplayItem> Applications { get; } = [];
    public ObservableCollection<WindowsServiceInfo> Services { get; } = [];

    public ApplicationsViewModel(IApplicationManager appManager, IServiceManager serviceManager)
    {
        _appManager = appManager;
        _serviceManager = serviceManager;
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = "Loading installed applications and Windows services...";
        try
        {
            var appsTask = _appManager.GetInstalledApplicationsAsync();
            var svcTask = _serviceManager.GetServicesAsync();
            await Task.WhenAll(appsTask, svcTask);

            _allApps = (await appsTask)
                .OrderBy(a => a.Name)
                .Select(a => new AppDisplayItem(a, a.EstimatedSizeBytes > 0 ? FormatHelper.FormatBytes((ulong)a.EstimatedSizeBytes) : "--"))
                .ToList();

            _allServices = (await svcTask).OrderBy(s => s.DisplayName).ToList();

            ApplyFilter();
            StatusText = $"Loaded {_allApps.Count} installed application(s) and {_allServices.Count} Windows service(s).";
        }
        catch (Exception ex)
        {
            StatusText = $"Load failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UninstallAppAsync(AppDisplayItem? app)
    {
        if (app is null) return;
        var confirm = MessageBox.Show(
            $"Launch the official uninstaller for '{app.Name}'?",
            "Confirm Uninstall",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        var (_, msg) = await _appManager.LaunchUninstallerAsync(app.Raw);
        StatusText = msg;
    }

    private void ApplyFilter()
    {
        var q = SearchQuery.Trim();
        Applications.Clear();
        foreach (var app in (string.IsNullOrEmpty(q) ? _allApps : _allApps.Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase))).Take(300))
            Applications.Add(app);

        Services.Clear();
        foreach (var svc in (string.IsNullOrEmpty(q) ? _allServices : _allServices.Where(s => s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || s.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase))).Take(300))
            Services.Add(svc);
    }
}
