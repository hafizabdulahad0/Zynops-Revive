using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.App.ViewModels;

public sealed record ProcessDisplayItem(
    ProcessDetailInfo Raw,
    string MemoryFormatted,
    string ProtectionBadge)
{
    public int Pid => Raw.Pid;
    public string Name => Raw.Name;
    public string Publisher => Raw.Publisher;
    public string SignatureStatus => Raw.SignatureStatus;
    public string ExecutablePath => Raw.ExecutablePath;
    public bool CanTerminate => !Raw.IsProtectedSystemProcess;
}

public partial class ProcessManagerViewModel : ObservableObject
{
    private readonly IProcessAnalyzer _processAnalyzer;
    private List<ProcessDisplayItem> _allProcesses = [];

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _statusText = "Click Refresh to inspect active processes.";

    public ObservableCollection<ProcessDisplayItem> Processes { get; } = [];

    public ProcessManagerViewModel(IProcessAnalyzer processAnalyzer)
    {
        _processAnalyzer = processAnalyzer;
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = "Inspecting running processes...";
        try
        {
            var list = await _processAnalyzer.GetRunningProcessesAsync();
            _allProcesses = list
                .OrderByDescending(p => p.MemoryBytes)
                .Select(p => new ProcessDisplayItem(
                    p,
                    FormatHelper.FormatBytes((ulong)Math.Max(0, p.MemoryBytes)),
                    p.IsProtectedSystemProcess ? "Protected OS" : "User / App"))
                .ToList();

            ApplyFilter();
            StatusText = $"Loaded {_allProcesses.Count} active process(es).";
        }
        catch (Exception ex)
        {
            StatusText = $"Error loading processes: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task TerminateProcessAsync(ProcessDisplayItem? item)
    {
        if (item is null) return;
        if (item.Raw.IsProtectedSystemProcess)
        {
            StatusText = $"Refused: '{item.Name}' is a protected Windows system process.";
            return;
        }

        var confirm = MessageBox.Show(
            $"Terminate '{item.Name}' (PID {item.Pid})?\nUnsaved work in that application may be lost.",
            "Confirm Process Termination",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        var (success, message) = await _processAnalyzer.TryTerminateProcessAsync(item.Pid);
        StatusText = message;
        if (success)
            await LoadAsync();
    }

    private void ApplyFilter()
    {
        Processes.Clear();
        var q = SearchQuery.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _allProcesses
            : _allProcesses.Where(p =>
                p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase));

        foreach (var item in filtered.Take(250))
            Processes.Add(item);
    }
}
