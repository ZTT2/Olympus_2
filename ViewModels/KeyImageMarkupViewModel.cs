using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Mark up key image (DCM.17): arrows, rings and captions drawn on one slice of a saved series (most often an artifact record) with
/// the shared markup layer (<see cref="MarkupCanvas"/>, <see cref="ImageMarkup"/>); the marks are kept with the key image and drawn
/// on it in the test report.
/// </summary>
public sealed partial class KeyImageMarkupViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;

    public KeyImageMarkupViewModel(DialogManager? dialog, byte[] png, MarkupMarks marks, string subtitle)
    {
        _dialog = dialog;
        Subtitle = subtitle;
        using (var stream = new MemoryStream(png)) Picture = new Bitmap(stream);
        foreach (var r in marks.Rings) Rings.Add(r);
        foreach (var a in marks.Arrows) Arrows.Add(a);
        foreach (var c in marks.Captions) Captions.Add(c);
        Rings.CollectionChanged += (_, e) => Added(e, Rings);
        Arrows.CollectionChanged += (_, e) => Added(e, Arrows);
        Captions.CollectionChanged += (_, e) => Added(e, Captions);
    }

    public string Subtitle { get; }

    /// <summary>The dialog title; "Mark up key image" unless the caller says otherwise (Q20 uses it for attached photos).</summary>
    public string Title { get; init; } = "Mark up key image";

    /// <summary>The slice as the report prints it (window/level, colour), without image text.</summary>
    public Bitmap Picture { get; }

    public ObservableCollection<MarkupEllipse> Rings { get; } = new();
    public ObservableCollection<MarkupArrow> Arrows { get; } = new();
    public ObservableCollection<MarkupCaption> Captions { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArrowTool), nameof(IsRingTool), nameof(IsCaptionTool))]
    private MarkupTool _tool = MarkupTool.Arrow;

    /// <summary>The text a click places with the Caption tool.</summary>
    [ObservableProperty] private string _captionText = string.Empty;

    public bool IsArrowTool => Tool == MarkupTool.Arrow;
    public bool IsRingTool => Tool == MarkupTool.Ring;
    public bool IsCaptionTool => Tool == MarkupTool.Caption;

    /// <summary>The marks as they are now.</summary>
    public MarkupMarks Result => new(Rings.ToList(), Arrows.ToList(), Captions.ToList());

    /// <summary>True after Save.</summary>
    public bool Saved { get; private set; }

    // The lists marks were added to, latest last (Undo takes the last one back).
    private readonly List<System.Collections.IList> _order = [];

    private void Added(System.Collections.Specialized.NotifyCollectionChangedEventArgs e, System.Collections.IList list)
    {
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add) _order.Add(list);
        UndoCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void SetTool(string? name)
    {
        if (System.Enum.TryParse<MarkupTool>(name, out var tool)) Tool = tool;
    }

    private bool CanUndo() => _order.Count > 0;

    /// <summary>Takes the last mark added back.</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        var list = _order[^1];
        _order.RemoveAt(_order.Count - 1);
        if (list.Count > 0) list.RemoveAt(list.Count - 1);
        UndoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Removes every mark.</summary>
    [RelayCommand]
    private void ClearMarks()
    {
        Rings.Clear();
        Arrows.Clear();
        Captions.Clear();
        _order.Clear();
        UndoCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void Save()
    {
        Saved = true;
        _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog?.Close(this, new CloseDialogOptions { Success = false });
}
