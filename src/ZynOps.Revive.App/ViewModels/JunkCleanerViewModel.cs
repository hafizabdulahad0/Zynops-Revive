using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;
using ZynOps.Revive.Core.Utilities;

namespace ZynOps.Revive.App.ViewModels;

public partial class SelectableCleanupItem : ObservableObject
{
    public CleanupCandidate Candidate { get; }
    [ObservableProperty] private bool _isSelected;
    public string FilePath => Candidate.FilePath;
    public string DirectoryPath => Candidate.DirectoryPath;
    public string Category => Candidate.Category;
    public string SizeFormatted => FormatHelper.FormatBytes((ulong)Math.Max(0, Candidate.SizeBytes));
    public string Risk => Candidate.Risk.ToString();

    public SelectableCleanupItem(CleanupCandidate candidate)
    {
        Candidate = candidate;
        _isSelected = candidate.IsSelected;
    }
}

public partial class JunkCleanerViewModel : ObservableObject
{
    private readonly ICleanupEngine _cleanupEngine;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Click 'Analyze Junk' to safely scan temporary and cache directories.";
    [ObservableProperty] private string _recoverableSizeText = "0 B";

    public ObservableCollection<SelectableCleanupItem> Candidates { get; } = [];

    public JunkCleanerViewModel(ICleanupEngine cleanupEngine)
    {
        _cleanupEngine = cleanupEngine;
    }

    [RelayCommand]
    private async Task AnalyzeJunkAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Candidates.Clear();
        StatusText = "Scanning allowlisted temporary & cache directories...";

        try
        {
            var items = await _cleanupEngine.IdentifyJunkAsync();
            long total = 0;
            foreach (var item in items)
            {
                Candidates.Add(new SelectableCleanupItem(item));
                total += item.SizeBytes;
            }
            RecoverableSizeText = FormatHelper.FormatBytes((ulong)Math.Max(0, total));
            StatusText = $"Found {items.Count} safe cleanup candidate(s) totaling {RecoverableSizeText}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Error analyzing junk: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CleanApprovedAsync()
    {
        if (IsBusy) return;
        var selected = Candidates.Where(c => c.IsSelected).Select(c => c.Candidate).ToList();
        if (selected.Count == 0)
        {
            StatusText = "No items selected for cleanup.";
            return;
        }

        long totalBytes = selected.Sum(s => s.SizeBytes);
        var confirm = MessageBox.Show(
            $"Remove {selected.Count} selected temporary/cache file(s) ({FormatHelper.FormatBytes((ulong)Math.Max(0, totalBytes))})?\n\nProtected system folders and personal documents are never touched.",
            "Confirm Safe Cleanup",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        IsBusy = true;
        StatusText = "Removing approved temporary files...";

        try
        {
            var result = await _cleanupEngine.ExecuteCleanupAsync(selected);
            StatusText = $"Removed {result.FilesRemoved} file(s), recovered {FormatHelper.FormatBytes((ulong)Math.Max(0, result.BytesRecovered))}. Skipped/in-use: {result.FilesFailedOrInUse}.";
            await AnalyzeJunkAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Cleanup failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
