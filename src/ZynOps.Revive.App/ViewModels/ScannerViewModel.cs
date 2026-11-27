using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public partial class ScannerViewModel : ObservableObject
{
    private readonly ISystemScanner _scanner;
    private CancellationTokenSource? _cts;

    [ObservableProperty] private ScanType _selectedScanType = ScanType.Quick;
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private int _progressPercent;
    [ObservableProperty] private string _currentStepText = "Select a scan mode and click Start Scan.";
    [ObservableProperty] private string _summaryText = "No scan run in this session yet.";

    public IReadOnlyList<ScanType> AvailableScanTypes { get; } = Enum.GetValues<ScanType>();
    public ObservableCollection<ScanIssue> Issues { get; } = [];

    public ScannerViewModel(ISystemScanner scanner)
    {
        _scanner = scanner;
        _scanner.ProgressChanged += (_, e) =>
        {
            App.Current.Dispatcher.Invoke(() =>
            {
                ProgressPercent = e.PercentComplete;
                CurrentStepText = $"{e.CurrentStep}: {e.Details}";
            });
        };
    }

    [RelayCommand]
    private async Task StartScanAsync()
    {
        if (IsScanning) return;
        _cts = new CancellationTokenSource();
        IsScanning = true;
        ProgressPercent = 0;
        Issues.Clear();

        try
        {
            var result = await _scanner.RunScanAsync(SelectedScanType, _cts.Token);
            foreach (var issue in result.Issues)
                Issues.Add(issue);

            SummaryText = $"{result.ScanType} scan completed at {result.CompletedAt.ToLocalTime():T} — {result.Issues.Count} finding(s).";
            CurrentStepText = "Scan complete.";
        }
        catch (OperationCanceledException)
        {
            SummaryText = "Scan cancelled by user.";
            CurrentStepText = "Cancelled.";
        }
        catch (Exception ex)
        {
            SummaryText = $"Scan error: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    [RelayCommand]
    private void CancelScan()
    {
        _cts?.Cancel();
    }
}
