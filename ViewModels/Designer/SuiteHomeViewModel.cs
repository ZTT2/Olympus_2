using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;

namespace Olympus_2.ViewModels;

/// <summary>The suite home (the card screen for the open draft). The cards are fixed; <see cref="Update"/> refreshes them from the draft.</summary>
public sealed partial class SuiteHomeViewModel : ObservableObject
{
    private readonly SuiteHomeCardViewModel _inputPages;
    private readonly SuiteHomeCardViewModel _publish;
    private readonly SuiteHomeCardViewModel _outline;
    private readonly SuiteHomeCardViewModel _scope;

    /// <summary>The cards in order: Tests and Outline, Input Pages, Scope, Preview, Publish. The problem count is a chip in the header (<see cref="ProblemsCommand"/>), not a card.</summary>
    public ObservableCollection<SuiteHomeCardViewModel> Cards { get; } = new();

    /// <summary>Creates the home with its five cards.</summary>
    public SuiteHomeViewModel()
    {
        _outline = Card("Tests and Outline", SuiteScreen.Outline, "list", "Edit Tests", LucideIconKind.Pencil);
        _outline.Description = "The tests in this suite and the groups they sit in.";
        _inputPages = Card("Input Pages", SuiteScreen.InputPages, "file-input", "Edit Pages", LucideIconKind.Pencil);
        _inputPages.Description = "The pages where the physicist enters the measurements.";
        _inputPages.IsAvailable = InputPagesAvailable;
        _inputPages.UnavailableText = "Coming with input pages";
        _scope = Card("Scope", SuiteScreen.Scope, "layers", "Edit Scope", LucideIconKind.Pencil);
        _scope.Description = "Which units get which tests.";
        var preview = Card("Preview", SuiteScreen.Preview, "play", "Open Preview", LucideIconKind.Eye);
        preview.Description = "Check a test and try the draft on a unit.";
        preview.Summary = "Preview a test and try the draft on a unit";
        _publish = Card("Publish", SuiteScreen.Publish, "upload", "Review", LucideIconKind.Send);
        _publish.Description = "Make this draft the next version of the suite.";
        Update(0, 0, 0, 0, 0);
    }

    private SuiteHomeCardViewModel Card(string title, SuiteScreen screen, string icon, string action, LucideIconKind actionIcon)
    {
        var card = new SuiteHomeCardViewModel { Title = title, Screen = screen, IconName = icon, ActionText = action, ActionIcon = actionIcon };
        Cards.Add(card);
        return card;
    }

    /// <summary>Opens a screen through the page's leave check; the page sets it and every card uses it.</summary>
    public Func<SuiteScreen, Task>? Navigate
    {
        set
        {
            _navigate = value;
            foreach (var card in Cards) card.Navigate = value;
        }
    }

    private Func<SuiteScreen, Task>? _navigate;

    /// <summary>The number of problems (errors plus warnings) in the draft; the header chip shows it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasProblems), nameof(ProblemsText))] private int _problemCount;

    /// <summary>True when any error blocks publishing (the chip is then an error chip, else a warning chip).</summary>
    [ObservableProperty] private bool _hasErrors;

    /// <summary>True when the draft has problems: the header chip shows only then.</summary>
    public bool HasProblems => ProblemCount > 0;

    /// <summary>The chip text: "1 problem", "2 problems".</summary>
    public string ProblemsText => $"{ProblemCount} {(ProblemCount == 1 ? "problem" : "problems")}";

    /// <summary>Opens the Problems screen (through the page's leave check); the header chip runs it.</summary>
    [RelayCommand]
    private Task OpenProblems() => _navigate is { } go ? go(SuiteScreen.Problems) : Task.CompletedTask;

    /// <summary>True by default, so the Input Pages card is enabled and shows its page count. Set false to show the card disabled.</summary>
    [ObservableProperty] private bool _inputPagesAvailable = true;

    private int _pageCount;

    /// <summary>The line under the suite name: "Draft of version 1 · saved 14:05", "Draft · saved 14:05", "Draft of version 1" or "Draft".</summary>
    [ObservableProperty] private string _draftText = "Draft";

    /// <summary>Sets <see cref="DraftText"/> from the draft base version number and its last save time (local time); either may be null.</summary>
    public void SetDraftInfo(int? basedOnVersion, DateTime? savedLocal)
    {
        var text = basedOnVersion is { } n ? $"Draft of version {n}" : "Draft";
        if (savedLocal is { } t) text += $" · saved {t:HH:mm}";
        DraftText = text;
    }

    private string PagesSummary(int count) => InputPagesAvailable ? $"{count} input {(count == 1 ? "page" : "pages")}" : string.Empty;

    partial void OnInputPagesAvailableChanged(bool value)
    {
        _inputPages.IsAvailable = value;
        _inputPages.Summary = PagesSummary(_pageCount);
        _inputPages.Count = value ? _pageCount.ToString() : string.Empty;
    }

    /// <summary>Refreshes the card summaries and tones from the open draft's numbers.</summary>
    /// <param name="testCount">Suite tests in the draft.</param>
    /// <param name="groupCount">Groups (<c>SuiteTest.Section</c> values) in the draft.</param>
    /// <param name="layerCount">Override layers.</param>
    /// <param name="errorCount">Problems that block publishing.</param>
    /// <param name="warningCount">Warning problems.</param>
    /// <param name="pageCount">Input pages in the draft.</param>
    public void Update(int testCount, int groupCount, int layerCount, int errorCount, int warningCount, int pageCount = 0)
    {
        _outline.Summary = $"{testCount} {(testCount == 1 ? "test" : "tests")} in {groupCount} {(groupCount == 1 ? "group" : "groups")}";
        _inputPages.Summary = PagesSummary(pageCount);
        _inputPages.Count = InputPagesAvailable ? pageCount.ToString() : string.Empty;
        _outline.Count = testCount.ToString();
        _scope.Count = layerCount.ToString();
        ProblemCount = errorCount + warningCount;
        HasErrors = errorCount > 0;
        // The one Primary on the screen is Edit Tests, with or without problems.
        _outline.IsPrimaryAction = true;
        _pageCount = pageCount;
        _scope.Summary = $"{layerCount} override {(layerCount == 1 ? "layer" : "layers")}";
        _publish.Summary = errorCount > 0
            ? $"{errorCount} {(errorCount == 1 ? "problem" : "problems")} to fix first"
            : "Check and publish this draft";
        _publish.Tone = errorCount > 0 ? SuiteHomeTone.Blocked : warningCount > 0 ? SuiteHomeTone.Attention : SuiteHomeTone.None;
    }
}
