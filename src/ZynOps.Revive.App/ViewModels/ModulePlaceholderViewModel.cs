using CommunityToolkit.Mvvm.ComponentModel;

namespace ZynOps.Revive.App.ViewModels;

public sealed class ModulePlaceholderViewModel : ObservableObject
{
    public string Title { get; }
    public string PhaseBadge { get; }
    public string Description { get; }
    public IReadOnlyList<string> PlannedCapabilities { get; }

    public ModulePlaceholderViewModel(
        string title,
        string phaseBadge,
        string description,
        IReadOnlyList<string> plannedCapabilities)
    {
        Title = title;
        PhaseBadge = phaseBadge;
        Description = description;
        PlannedCapabilities = plannedCapabilities;
    }
}
