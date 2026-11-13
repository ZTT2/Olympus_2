using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;

namespace Olympus_2.ViewModels;

/// <summary>How a suite home card is drawn: plain, needs attention, or blocked.</summary>
public enum SuiteHomeTone
{
    None,
    Attention,
    Blocked
}

/// <summary>One card on the suite home; <see cref="SuiteHomeViewModel.Update"/> sets its summary and tone from the open draft.</summary>
public sealed partial class SuiteHomeCardViewModel : ObservableObject
{
    /// <summary>Opens a screen through the page's leave check; set by the page.</summary>
    public Func<SuiteScreen, Task>? Navigate { get; set; }

    [ObservableProperty] private string _title = string.Empty;

    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>The screen the card's Open button shows.</summary>
    [ObservableProperty] private SuiteScreen _screen;

    /// <summary>The card's icon by its Lucide name ("list", "file-input", "layers", "play", "triangle-alert", "upload").</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IconKind))] private string _iconName = string.Empty;

    /// <summary>The card's icon as a Lucide icon kind (the view draws this one). An unknown name gives the list icon.</summary>
    public LucideIconKind IconKind => IconName switch
    {
        "list" => LucideIconKind.List,
        "file-input" => LucideIconKind.FileInput,
        "layers" => LucideIconKind.Layers,
        "play" => LucideIconKind.Play,
        "triangle-alert" => LucideIconKind.TriangleAlert,
        "upload" => LucideIconKind.Send,
        _ => LucideIconKind.List
    };

    /// <summary>A one-line description of what the screen is for (shown under the title).</summary>
    [ObservableProperty] private string _description = string.Empty;

    /// <summary>The big number on the card ("9", "3"), or empty when the card has none.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCount))] private string _count = string.Empty;

    /// <summary>True when the card shows a big number.</summary>
    public bool HasCount => Count.Length > 0;

    /// <summary>The label of the card's action button; it names what happens ("Edit Tests", "View Problems").</summary>
    [ObservableProperty] private string _actionText = "Open";

    /// <summary>The icon of the card's action button.</summary>
    [ObservableProperty] private LucideIconKind _actionIcon = LucideIconKind.FolderOpen;

    /// <summary>True when the action button is the main action of the screen: the Problems card while there are errors, else the Tests and Outline card.</summary>
    [ObservableProperty] private bool _isPrimaryAction;

    [ObservableProperty] private SuiteHomeTone _tone;

    /// <summary>False when the card is disabled (Input Pages until P6).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OpenCommand))] private bool _isAvailable = true;

    /// <summary>The text shown on a disabled card, e.g. "Coming with input pages".</summary>
    [ObservableProperty] private string _unavailableText = string.Empty;

    private bool CanOpen() => IsAvailable;

    /// <summary>Opens the card's screen.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task Open() => Navigate is { } go ? go(Screen) : Task.CompletedTask;
}
