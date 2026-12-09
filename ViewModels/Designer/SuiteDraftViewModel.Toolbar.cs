using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DraftChipText), nameof(SaveStateText))] private DateTime? _savedAt;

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

    /// <summary>The designer frame's state pill (TST-06, info tone): "Draft v3".</summary>
    public string StateText => $"Draft v{DraftNumber}";

    /// <summary>
    /// The designer frame's save-state line (TST-06): "Saved 10:42", "Unsaved changes, last saved 10:42" (edits save every two minutes
    /// and on leaving), "Not saved yet", or "Not saved: retry with Save draft (Ctrl+S)" after a refused save.
    /// </summary>
    public string SaveStateText
    {
        get
        {
            if (!string.IsNullOrEmpty(SaveError)) return "Not saved: retry with Save draft (Ctrl+S)";
            if (IsDirty) return SavedAt is { } last ? $"Unsaved changes, last saved {last:HH:mm}" : "Unsaved changes";
            return SavedAt is { } at ? $"Saved {at:HH:mm}" : "Not saved yet";
        }
    }

    /// <summary>The problems pill (TST-06): "2 errors", "3 warnings", "1 error, 2 warnings" or "No problems".</summary>
    public string ProblemsChipText => (ErrorCount, WarningCount) switch
    {
        (0, 0) => "No problems",
        (> 0, 0) => ErrorsText,
        (0, _) => WarningsText,
        _ => $"{ErrorsText}, {WarningsText}"
    };

    /// <summary>The problems pill's tone: Bad with an error, Warn with only warnings, else Ok.</summary>
    public string ProblemsTone => HasErrors ? StatusBadgeCell.Bad : HasWarnings ? StatusBadgeCell.Warn : StatusBadgeCell.Ok;

    /// <summary>True when there is an error or a warning (the problems chip is tinted).</summary>
    public bool HasProblemsToShow => ErrorCount + WarningCount > 0;

    /// <summary>Called when the core's dirty flag changed: a draft that became clean was just saved.</summary>
    private void OnDirtyChanged()
    {
        if (!IsDirty) SavedAt = DateTime.Now;
        OnPropertyChanged(nameof(DraftChipText));
        OnPropertyChanged(nameof(SaveStateText));
    }

    /// <summary>Called after the problems were checked again.</summary>
    private void OnProblemsCounted()
    {
        OnPropertyChanged(nameof(ProblemsChipText));
        OnPropertyChanged(nameof(HasProblemsToShow));
        OnPropertyChanged(nameof(ProblemsTone));
    }
}
