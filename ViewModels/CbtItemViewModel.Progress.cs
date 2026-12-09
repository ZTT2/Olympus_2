using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;

namespace Olympus_2.ViewModels;

/// <summary>A trainee's progress on a block or section (CBT-09): Done, New since the last visit, and a section's "8 of 12 done".</summary>
public sealed partial class CbtItemViewModel
{
    /// <summary>The signed-in account marked this content block Done (or watched the video to 90 %).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DoneText), nameof(DoneTip), nameof(DoneIcon), nameof(ShowsNew))]
    private bool _isDone;

    /// <summary>Added by someone else since the account's last visit to the page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsNew))]
    private bool _isNew;

    /// <summary>A section's content blocks marked Done, of <see cref="ProgressTotal"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(ProgressPercent), nameof(HasProgress))]
    private int _progressDone;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(ProgressPercent), nameof(HasProgress))]
    private int _progressTotal;

    /// <summary>Mark as Done is offered (a content block, an account signed in).</summary>
    [ObservableProperty] private bool _canMarkDone;

    /// <summary>The "New" pill shows until the block is Done.</summary>
    public bool ShowsNew => IsNew && !IsDone;

    /// <summary>The toggle's word: "Done" once marked, else "Mark as Done".</summary>
    public string DoneText => IsDone ? "Done" : "Mark as Done";

    /// <summary>The row's toggle icon: a filled check once Done, an empty circle before.</summary>
    public LucideIconKind DoneIcon => IsDone ? LucideIconKind.CircleCheck : LucideIconKind.Circle;

    public string DoneTip => IsDone ? "Marked Done: click to mark it not done" : "Mark this item Done; your progress shows on its section and library";

    /// <summary>A section with content shows its progress bar.</summary>
    public bool HasProgress => IsSection && ProgressTotal > 0;

    /// <summary>"8 of 12 done".</summary>
    public string ProgressText => string.Create(CultureInfo.CurrentCulture, $"{ProgressDone} of {ProgressTotal} done");

    /// <summary>0–100 for the bar.</summary>
    public double ProgressPercent => ProgressTotal == 0 ? 0 : 100.0 * ProgressDone / ProgressTotal;
}
