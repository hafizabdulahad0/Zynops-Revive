using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public partial class StartupManagerViewModel : ObservableObject
{
    private readonly IStartupManager _startupManager;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Loading startup entries...";

    public ObservableCollection<StartupEntry> StartupEntries { get; } = [];

    public StartupManagerViewModel(IStartupManager startupManager)
    {
        _startupManager = startupManager;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var items = await _startupManager.GetStartupItemsAsync();
            StartupEntries.Clear();
            foreach (var item in items)
                StartupEntries.Add(item);
            StatusText = $"Detected {items.Count} startup entry(ies) across Registry and Startup folders.";
        }
        catch (Exception ex)
        {
            StatusText = $"Failed to load startup entries: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleStartupAsync(StartupEntry? entry)
    {
        if (entry is null || IsBusy) return;
        IsBusy = true;
        try
        {
            var (success, message) = await _startupManager.SetStartupEnabledAsync(entry, !entry.IsEnabled);
            StatusText = message;
            if (success)
                await LoadInternalAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadInternalAsync()
    {
        var items = await _startupManager.GetStartupItemsAsync();
        StartupEntries.Clear();
        foreach (var item in items)
            StartupEntries.Add(item);
    }
}
