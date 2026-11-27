using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public partial class WindowsRepairViewModel : ObservableObject
{
    private readonly IRepairEngine _repairEngine;
    private readonly StringBuilder _outputBuilder = new();

    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _consoleOutput = "Select a Windows diagnostic or repair operation below. All commands use strict allowlisted Microsoft system utilities.";
    [ObservableProperty] private string _lastResultBanner = "Ready";

    public IReadOnlyList<RepairCommandDefinition> Operations { get; }

    public WindowsRepairViewModel(IRepairEngine repairEngine)
    {
        _repairEngine = repairEngine;
        Operations = repairEngine.GetAvailableOperations();
    }

    [RelayCommand]
    private async Task RunOperationAsync(RepairCommandDefinition? def)
    {
        if (def is null || IsRunning) return;

        var confirm = MessageBox.Show(
            $"Run '{def.DisplayName}'?\n\nPurpose: {def.Purpose}\nCommand: {def.Executable} {def.Arguments}",
            "Confirm Windows Repair Operation",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        IsRunning = true;
        _outputBuilder.Clear();
        ConsoleOutput = $"Starting {def.DisplayName}...\n";
        LastResultBanner = $"Running {def.DisplayName}...";

        var progress = new Progress<string>(line =>
        {
            _outputBuilder.AppendLine(line);
            ConsoleOutput = _outputBuilder.ToString();
        });

        try
        {
            var result = await _repairEngine.RunDiagnosticAsync(def.Operation, progress);
            if (!string.IsNullOrWhiteSpace(result.Output) && _outputBuilder.Length == 0)
                ConsoleOutput = result.Output;
            LastResultBanner = $"{result.Summary} (Exit Code: {result.ExitCode})";
        }
        finally
        {
            IsRunning = false;
        }
    }
}
