using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public partial class RecoveryViewModel : ObservableObject
{
    private readonly IRecoveryManager _recoveryManager;
    private readonly IDatabaseService _db;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Configuration snapshots record original settings before system changes. Note: Restore points are not substitutes for personal file backups.";

    public ObservableCollection<ConfigurationSnapshot> Snapshots { get; } = [];

    public RecoveryViewModel(IRecoveryManager recoveryManager, IDatabaseService db)
    {
        _recoveryManager = recoveryManager;
        _db = db;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var list = await _recoveryManager.GetSnapshotsAsync();
            Snapshots.Clear();
            foreach (var s in list)
                Snapshots.Add(s);
            StatusText = list.Count == 0
                ? "No configuration snapshots recorded yet. Snapshots are created automatically before system modifications."
                : $"Loaded {list.Count} configuration snapshot(s).";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task MarkRestoredAsync(ConfigurationSnapshot? snapshot)
    {
        if (snapshot is null || snapshot.IsRestored) return;
        var ok = await _recoveryManager.MarkSnapshotRestoredAsync(snapshot.Id);
        if (ok)
        {
            StatusText = $"Snapshot #{snapshot.Id} marked as restored.";
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task BackupDatabaseAsync()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Backup ZynOps Revive Database",
            Filter = "SQLite Database (*.db)|*.db",
            FileName = $"ZynOpsRevive_Backup_{DateTime.Now:yyyyMMdd_HHmm}.db"
        };
        if (dlg.ShowDialog() != true) return;

        await _db.BackupDatabaseAsync(dlg.FileName);
        StatusText = $"Database backed up to {Path.GetFileName(dlg.FileName)}.";
    }
}
