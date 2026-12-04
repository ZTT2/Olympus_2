using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>The draft's part of the suite toolbar: the draft chip ("Draft v3 · from v2 · saved 10:42") and the problems chip.</summary>
public partial class SuiteDraftViewModel
{
    /// <summary>The number this draft gets when it is published: one more than the suite's newest published or retired version.</summary>
    public int DraftNumber { get; init; } = 1;

    /// <summary>The version number the draft was copied from, or null for a draft started empty.</summary>
    public int? BasedOnNumber { get; init; }

    /// <summary>True when Open Suite made this draft (the suite had none); the chip's tooltip says so.</summary>
    public bool MadeOnOpen { get; init; }

    /// <summary>When the draft was last written to the database (local time): set from the stored row, then after every save.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DraftChipText))] private DateTime? _savedAt;

    /// <summary>"Draft v3 · from v2 · saved 10:42"; "unsaved changes" in place of the time while edits wait for a save.</summary>
    public string DraftChipText
    {
        get
        {
            var from = BasedOnNumber is { } b ? $" · from v{b}" : string.Empty;
            var state = IsDirty ? "unsaved changes" : SavedAt is { } at ? $"saved {at:HH:mm}" : "not saved yet";
            return $"Draft v{DraftNumber}{from} · {state}";
        }
    }

    /// <summary>The chip's tooltip: where the draft came from and what Publish makes of it.</summary>
    public string DraftChipTip
    {
        get
        {
            var made = BasedOnNumber is { } b
                ? MadeOnOpen ? $"Opening the suite made this draft from v{b}." : $"This draft was made from v{b}."
                : MadeOnOpen ? "Opening the suite made this empty draft." : "This draft was started empty.";
            return $"{made} Publish turns it into v{DraftNumber}. Edits save every two minutes, on leaving and with Save Draft (Ctrl+S).";
        }
    }

    /// <summary>"No problems", "1 problem", "4 problems": the errors and warnings Publish shows.</summary>
    public string ProblemsChipText => ErrorCount + WarningCount is var n and > 0 ? n.Plural("problem") : "No problems";

    /// <summary>True when there is an error or a warning (the problems chip is tinted).</summary>
    public bool HasProblemsToShow => ErrorCount + WarningCount > 0;

    /// <summary>Called when the core's dirty flag changed: a draft that became clean was just saved.</summary>
    private void OnDirtyChanged()
    {
        if (!IsDirty) SavedAt = DateTime.Now;
        OnPropertyChanged(nameof(DraftChipText));
    }

    /// <summary>Called after the problems were checked again.</summary>
    private void OnProblemsCounted()
    {
        OnPropertyChanged(nameof(ProblemsChipText));
        OnPropertyChanged(nameof(HasProblemsToShow));
    }
}
