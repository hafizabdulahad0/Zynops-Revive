using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.App.ViewModels;

public partial class SecurityCenterViewModel : ObservableObject
{
    private readonly ISecurityEngine _securityEngine;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _defenderStatusSummary = "Checking Microsoft Defender...";
    [ObservableProperty] private string _signatureVersion = "--";
    [ObservableProperty] private string _lastScanInfo = "--";
    [ObservableProperty] private string _filePathToInspect = string.Empty;
    [ObservableProperty] private string _fileInspectionSummary = "Select or enter a file path to compute its SHA-256 hash and verify its digital signature.";
    [ObservableProperty] private string _sha256Text = "--";
    [ObservableProperty] private string _signatureResultText = "--";
    [ObservableProperty] private string _scanActionStatus = string.Empty;

    public SecurityCenterViewModel(ISecurityEngine securityEngine)
    {
        _securityEngine = securityEngine;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var status = await _securityEngine.GetDefenderStatusAsync();
            DefenderStatusSummary = status.StatusSummary;
            SignatureVersion = string.IsNullOrWhiteSpace(status.SignatureVersion) ? "Unavailable" : status.SignatureVersion;
            LastScanInfo = status.LastQuickScanTime.HasValue
                ? $"Last Quick Scan: {status.LastQuickScanTime.Value.ToLocalTime():g}"
                : "Last Quick Scan: Unknown";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task TriggerQuickScanAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        ScanActionStatus = "Running Microsoft Defender Quick Scan...";
        try
        {
            var (success, output) = await _securityEngine.TriggerDefenderQuickScanAsync();
            ScanActionStatus = success ? $"Defender Quick Scan completed. {output}" : output;
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BrowseFile()
    {
        var dlg = new OpenFileDialog { Title = "Select File to Inspect" };
        if (dlg.ShowDialog() == true)
            FilePathToInspect = dlg.FileName;
    }

    [RelayCommand]
    private async Task InvestigateFileAsync()
    {
        if (string.IsNullOrWhiteSpace(FilePathToInspect)) return;
        var res = await _securityEngine.InvestigateFileAsync(FilePathToInspect);
        if (!res.Exists)
        {
            FileInspectionSummary = res.AssessmentNote;
            Sha256Text = "--";
            SignatureResultText = "--";
            return;
        }

        Sha256Text = res.Sha256Hash;
        SignatureResultText = $"{res.SignatureStatus} ({res.Publisher})";
        FileInspectionSummary = $"{FormatHelper.FormatBytes((ulong)Math.Max(0, res.SizeBytes))} • {res.AssessmentNote}";
    }
}
