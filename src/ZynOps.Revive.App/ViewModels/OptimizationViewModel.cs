using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public partial class OptimizationViewModel : ObservableObject
{
    private readonly IHardwareDetector _hardwareDetector;
    private readonly IOptimizationEngine _optimizationEngine;
    private readonly IUpdateAssessment _updateAssessment;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _tierSummary = "Click Refresh Analysis to inspect hardware-aware recommendations and Windows compatibility.";
    [ObservableProperty] private string _win11Summary = "--";
    [ObservableProperty] private string _tpmAndSecureBootText = "--";

    public ObservableCollection<OptimizationRecommendation> Recommendations { get; } = [];
    public ObservableCollection<string> UpdateRecommendations { get; } = [];

    public OptimizationViewModel(
        IHardwareDetector hardwareDetector,
        IOptimizationEngine optimizationEngine,
        IUpdateAssessment updateAssessment)
    {
        _hardwareDetector = hardwareDetector;
        _optimizationEngine = optimizationEngine;
        _updateAssessment = updateAssessment;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var profile = await _hardwareDetector.GetFullHardwareProfileAsync();
            TierSummary = $"{profile.Tier}: {profile.TierReason}";

            var recs = _optimizationEngine.AnalyzeAndRecommend(profile);
            Recommendations.Clear();
            foreach (var r in recs)
                Recommendations.Add(r);

            var compat = await _updateAssessment.AssessSystemAsync(profile);
            Win11Summary = compat.Summary;
            TpmAndSecureBootText = $"TPM 2.0: {(compat.HasTpm20 ? "Present" : "Not Detected / Unavailable")} • Secure Boot: {(compat.IsSecureBootEnabled ? "Enabled" : "Disabled / Unavailable")} • RAM >= 4GB: {compat.MeetsRamRequirement} • Storage >= 64GB: {compat.MeetsStorageRequirement}";

            UpdateRecommendations.Clear();
            foreach (var u in compat.Recommendations)
                UpdateRecommendations.Add(u);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
