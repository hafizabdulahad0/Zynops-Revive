using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.Core.Models;

namespace ZynOps.Revive.App.ViewModels;

public sealed record ChatMessageItem(string Sender, string Body, IReadOnlyList<string> Evidence, IReadOnlyList<string> Actions);

public partial class AiAssistantViewModel : ObservableObject
{
    private readonly IAiDiagnosticAssistant _ai;
    private readonly IHardwareDetector _hardwareDetector;
    private readonly IQuickSystemOverviewProvider _overview;

    [ObservableProperty] private string _questionText = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public ObservableCollection<ChatMessageItem> Messages { get; } = [];

    public IReadOnlyList<string> SuggestedPrompts { get; } =
    [
        "Why is my PC slow?",
        "Why is my RAM usage high?",
        "Why is startup taking long?",
        "What is my Windows 10/11 update status?"
    ];

    public AiAssistantViewModel(
        IAiDiagnosticAssistant ai,
        IHardwareDetector hardwareDetector,
        IQuickSystemOverviewProvider overview)
    {
        _ai = ai;
        _hardwareDetector = hardwareDetector;
        _overview = overview;

        Messages.Add(new ChatMessageItem(
            "ZynOps Assistant",
            "Ask any diagnostic question about your PC's CPU, RAM, storage, startup, or Windows support status. Responses use real live telemetry and never execute arbitrary shell commands.",
            [],
            []));
    }

    [RelayCommand]
    private async Task AskAsync(string? presetPrompt = null)
    {
        var q = string.IsNullOrWhiteSpace(presetPrompt) ? QuestionText.Trim() : presetPrompt;
        if (string.IsNullOrWhiteSpace(q) || IsBusy) return;

        if (string.IsNullOrWhiteSpace(presetPrompt))
            QuestionText = string.Empty;

        Messages.Add(new ChatMessageItem("You", q, [], []));
        IsBusy = true;

        try
        {
            var profile = await _hardwareDetector.GetFullHardwareProfileAsync();
            var metrics = await _hardwareDetector.GetLiveMetricsAsync();
            var health = await _overview.AssessCurrentHealthAsync(profile, metrics);

            var response = await _ai.AskAsync(q, profile, metrics, health);
            Messages.Add(new ChatMessageItem(
                "ZynOps Assistant",
                $"{response.Answer}\n\n{response.SafetyNote}",
                response.EvidenceUsed,
                response.RecommendedActions));
        }
        finally
        {
            IsBusy = false;
        }
    }
}
