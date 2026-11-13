using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the walkthrough editor needs from the page: the makes and models offered in the manufacturer note boxes (those of
/// existing units of the suite's modality and of the draft's override layers) and the step image store.
/// </summary>
public sealed class WalkthroughEditorContext
{
    /// <summary>The makes of existing units that the make box offers; empty by default.</summary>
    public IReadOnlyList<string> KnownMakes { get; init; } = Array.Empty<string>();

    /// <summary>The known models of a make; returns none by default.</summary>
    public Func<string, IReadOnlyList<string>> ModelsForMake { get; init; } = _ => Array.Empty<string>();

    /// <summary>The suite's modality (such as "CT"); the Make and Model dropdowns of a manufacturer note offer that modality's reference models.</summary>
    public string? Modality { get; init; }

    /// <summary>The reference makes and models the manufacturer note dropdowns offer; null reads those of <see cref="Modality"/> when first needed.</summary>
    public MakeModelChoices? Choices { get; init; }

    /// <summary>The store step images are written to; null means the store for <c>TestSuites/images</c>.</summary>
    public ContentImageStore? ImageStore { get; init; }
}

/// <summary>
/// One row of a plain text list in the walkthrough editor (an equipment item or a note). Editing <see cref="Text"/> writes
/// the new text back to the model list at the row's current position and calls the changed callback.
/// </summary>
public sealed class WalkthroughTextRowViewModel : ObservableObject
{
    private readonly List<string> _modelList;
    private readonly IList<WalkthroughTextRowViewModel> _rows;
    private readonly Action _changed;
    private string _text;

    /// <summary>Creates a row for text that is already in (or about to be added to) <paramref name="modelList"/>.</summary>
    /// <param name="modelList">The model list the text is written back to.</param>
    /// <param name="rows">The row collection this row belongs to; its position there is the index in the model list.</param>
    /// <param name="text">The row's starting text.</param>
    /// <param name="changed">Called after every edit.</param>
    public WalkthroughTextRowViewModel(List<string> modelList, IList<WalkthroughTextRowViewModel> rows, string text, Action changed)
    {
        _modelList = modelList;
        _rows = rows;
        _text = text ?? string.Empty;
        _changed = changed;
    }

    /// <summary>The row's text.</summary>
    public string Text
    {
        get => _text;
        set
        {
            var v = value ?? string.Empty;
            if (_text == v) return;
            _text = v;
            var index = _rows.IndexOf(this);
            if (index >= 0 && index < _modelList.Count) _modelList[index] = v;
            OnPropertyChanged();
            _changed();
        }
    }
}

/// <summary>
/// The walkthrough editor of the test designer: edits one <see cref="TestWalkthrough"/> in place (its purpose, equipment,
/// steps with step images, notes and manufacturer notes). The model lists and the view-model collections are kept in step
/// at all times. It holds no Avalonia type: pictures are passed as bytes and stored paths and the view loads the bitmaps.
/// </summary>
public sealed partial class WalkthroughEditorViewModel : ObservableObject
{
    private readonly TestWalkthrough _walkthrough;
    private readonly Action _changed;
    private readonly WalkthroughEditorContext _context;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedStep))]
    private WalkthroughStepViewModel? _selectedStep;

    /// <summary>Creates the editor for a walkthrough.</summary>
    /// <param name="walkthrough">The walkthrough to edit in place.</param>
    /// <param name="changed">Called after every edit.</param>
    /// <param name="context">The make and model suggestions and the image store; null offers no suggestions and uses the <c>TestSuites/images</c> store.</param>
    public WalkthroughEditorViewModel(TestWalkthrough walkthrough, Action changed, WalkthroughEditorContext? context = null)
    {
        _walkthrough = walkthrough ?? throw new ArgumentNullException(nameof(walkthrough));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _context = context ?? new WalkthroughEditorContext();
        ImageStore = _context.ImageStore ?? new ContentImageStore("TestSuites/images");

        foreach (var text in _walkthrough.Equipment) Equipment.Add(new WalkthroughTextRowViewModel(_walkthrough.Equipment, Equipment, text, OnEdited));
        foreach (var step in _walkthrough.Steps) Steps.Add(CreateStep(step));
        foreach (var text in _walkthrough.Notes) Notes.Add(new WalkthroughTextRowViewModel(_walkthrough.Notes, Notes, text, OnEdited));
        foreach (var note in _walkthrough.ManufacturerNotes) ManufacturerNotes.Add(new ManufacturerNoteRowViewModel(note, OnEdited, _context));
        Renumber();
        SelectedStep = Steps.Count > 0 ? Steps[0] : null;
        Equipment.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoEquipment));
        Notes.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoNotes));
        ManufacturerNotes.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoManufacturerNotes));
    }

    /// <summary>Raised with a plain message when a picture could not be added to any step (the view shows it as a toast).</summary>
    public event Action<string>? ImageRejected;

    /// <summary>The store step images are written to and read from.</summary>
    public ContentImageStore ImageStore { get; }

    /// <summary>The walkthrough being edited.</summary>
    public TestWalkthrough Walkthrough => _walkthrough;

    /// <summary>What the test is for (multi-line plain text); blank is stored as null.</summary>
    public string Purpose
    {
        get => _walkthrough.Purpose ?? string.Empty;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value;
            if (_walkthrough.Purpose == v) return;
            _walkthrough.Purpose = v;
            OnPropertyChanged();
            OnEdited();
        }
    }

    /// <summary>The equipment rows.</summary>
    public ObservableCollection<WalkthroughTextRowViewModel> Equipment { get; } = new();

    /// <summary>The step cards, in order.</summary>
    public ObservableCollection<WalkthroughStepViewModel> Steps { get; } = new();

    /// <summary>The note rows.</summary>
    public ObservableCollection<WalkthroughTextRowViewModel> Notes { get; } = new();

    /// <summary>The manufacturer note rows.</summary>
    public ObservableCollection<ManufacturerNoteRowViewModel> ManufacturerNotes { get; } = new();

    /// <summary>True when the walkthrough has at least one step.</summary>
    public bool HasSteps => Steps.Count > 0;

    /// <summary>True when there is no equipment row (the Overview shows its empty state).</summary>
    public bool NoEquipment => Equipment.Count == 0;

    /// <summary>True when there is no note row.</summary>
    public bool NoNotes => Notes.Count == 0;

    /// <summary>True when there is no manufacturer note row.</summary>
    public bool NoManufacturerNotes => ManufacturerNotes.Count == 0;

    /// <summary>True when a step is selected (the Duplicate, Remove and move buttons are enabled).</summary>
    public bool HasSelectedStep => SelectedStep is not null;

    /// <summary>"No steps", "1 step" or "N steps".</summary>
    public string StepCountText => Steps.Count switch { 0 => "No steps", 1 => "1 step", var n => $"{n} steps" };

    // ------------------------------------------------------------------ steps

    /// <summary>Adds an empty step at the end and selects it.</summary>
    [RelayCommand]
    public void AddStep() => AddStepAt(Steps.Count);

    /// <summary>
    /// Adds a step at a position (for a file dropped between cards) and selects it; the position is limited to the list. The step
    /// can name a picture that is already stored, so it is added with its picture in one edit. Returns the new step.
    /// </summary>
    /// <param name="index">The position the new step takes, counting from 0.</param>
    /// <param name="imagePath">The stored path of a step image already written to the store, or null for an empty step.</param>
    public WalkthroughStepViewModel AddStepAt(int index, string? imagePath = null)
    {
        index = Math.Clamp(index, 0, Steps.Count);
        var step = new WalkthroughStep { Image = imagePath };
        var vm = CreateStep(step);
        _walkthrough.Steps.Insert(index, step);
        Steps.Insert(index, vm);
        StepsChanged();
        SelectedStep = vm;
        OnEdited();
        return vm;
    }

    /// <summary>
    /// Stores a picture and then adds a step at a position that shows it. The picture is written first, so a picture that is
    /// refused (not a readable image, or over 20 MB) adds no step, changes nothing and raises <see cref="ImageRejected"/>.
    /// Returns the new step, or null when none was added.
    /// </summary>
    /// <param name="index">The position the new step takes, counting from 0.</param>
    /// <param name="sourceBytes">The bytes of the picture file.</param>
    /// <param name="ct">Cancels the work.</param>
    public async Task<WalkthroughStepViewModel?> AddStepWithPictureAsync(int index, byte[] sourceBytes, CancellationToken ct = default)
    {
        try
        {
            var stored = await ImageStore.AddAsync(sourceBytes, ct);
            if (stored is null)
            {
                ImageRejected?.Invoke(WalkthroughStepViewModel.ImageRejectedMessage);
                return null;
            }
            return AddStepAt(index, stored);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Every picture file read the steps have started on the thread pool, as one task (finished when none is running); pure pool work, so tests may wait on it.</summary>
    internal Task PoolReads => Task.WhenAll(Steps.Select(s => s.PoolRead.ContinueWith(_ => { }, TaskScheduler.Default)));

    /// <summary>Lets go of the loaded picture bytes of every step (the editor was replaced or closed).</summary>
    public void ReleaseImages()
    {
        foreach (var step in Steps) step.ReleaseImage();
    }

    /// <summary>Inserts a copy of a step (text, picture and caption) after it and selects the copy; with no step given, copies the selected one.</summary>
    [RelayCommand]
    public void DuplicateStep(WalkthroughStepViewModel? step = null)
    {
        step ??= SelectedStep;
        if (step is null) return;
        var index = Steps.IndexOf(step);
        if (index < 0) return;

        var copy = new WalkthroughStep { Text = step.Step.Text, Image = step.Step.Image, Caption = step.Step.Caption };
        var vm = CreateStep(copy);
        _walkthrough.Steps.Insert(index + 1, copy);
        Steps.Insert(index + 1, vm);
        StepsChanged();
        SelectedStep = vm;
        OnEdited();
    }

    /// <summary>Removes a step (the selected one when none is given) and selects its neighbour.</summary>
    [RelayCommand]
    public void RemoveStep(WalkthroughStepViewModel? step = null)
    {
        step ??= SelectedStep;
        var index = step is null ? -1 : Steps.IndexOf(step);
        if (index < 0) return;

        var wasSelected = ReferenceEquals(SelectedStep, step);
        step!.ImageRejected -= OnStepImageRejected;
        _walkthrough.Steps.RemoveAt(index);
        Steps.RemoveAt(index);
        StepsChanged();
        if (wasSelected) SelectedStep = Steps.Count == 0 ? null : Steps[Math.Min(index, Steps.Count - 1)];
        CancelRemove();
        OnEdited();
    }

    /// <summary>Moves a step (the selected one when none is given) one place up (Alt+Up).</summary>
    [RelayCommand]
    public void MoveStepUp(WalkthroughStepViewModel? step = null)
    {
        step ??= SelectedStep;
        var index = step is null ? -1 : Steps.IndexOf(step);
        if (index > 0) MoveStep(index, index - 1);
    }

    /// <summary>Moves a step (the selected one when none is given) one place down (Alt+Down).</summary>
    [RelayCommand]
    public void MoveStepDown(WalkthroughStepViewModel? step = null)
    {
        step ??= SelectedStep;
        var index = step is null ? -1 : Steps.IndexOf(step);
        if (index >= 0 && index < Steps.Count - 1) MoveStep(index, index + 1);
    }

    /// <summary>Moves the step at <paramref name="from"/> so that it ends at <paramref name="to"/> (both zero-based; a drag-and-drop reorder). Out-of-range positions are limited to the list.</summary>
    public void MoveStep(int from, int to)
    {
        if (from < 0 || from >= Steps.Count) return;
        to = Math.Clamp(to, 0, Steps.Count - 1);
        if (from == to) return;

        var step = _walkthrough.Steps[from];
        _walkthrough.Steps.RemoveAt(from);
        _walkthrough.Steps.Insert(to, step);
        Steps.Move(from, to);
        Renumber();
        OnEdited();
    }

    // ------------------------------------------------------------------ equipment and notes

    /// <summary>Adds an empty equipment row.</summary>
    [RelayCommand]
    public void AddEquipment() => AddRow(_walkthrough.Equipment, Equipment);

    /// <summary>Removes an equipment row.</summary>
    [RelayCommand]
    public void RemoveEquipment(WalkthroughTextRowViewModel? row) => RemoveRow(_walkthrough.Equipment, Equipment, row);

    /// <summary>Moves an equipment row one place up.</summary>
    [RelayCommand]
    public void MoveEquipmentUp(WalkthroughTextRowViewModel? row) => MoveRow(_walkthrough.Equipment, Equipment, row, -1);

    /// <summary>Moves an equipment row one place down.</summary>
    [RelayCommand]
    public void MoveEquipmentDown(WalkthroughTextRowViewModel? row) => MoveRow(_walkthrough.Equipment, Equipment, row, 1);

    /// <summary>Adds an empty note row.</summary>
    [RelayCommand]
    public void AddNote() => AddRow(_walkthrough.Notes, Notes);

    /// <summary>Removes a note row.</summary>
    [RelayCommand]
    public void RemoveNote(WalkthroughTextRowViewModel? row) => RemoveRow(_walkthrough.Notes, Notes, row);

    /// <summary>Moves a note row one place up.</summary>
    [RelayCommand]
    public void MoveNoteUp(WalkthroughTextRowViewModel? row) => MoveRow(_walkthrough.Notes, Notes, row, -1);

    /// <summary>Moves a note row one place down.</summary>
    [RelayCommand]
    public void MoveNoteDown(WalkthroughTextRowViewModel? row) => MoveRow(_walkthrough.Notes, Notes, row, 1);

    // ------------------------------------------------------------------ manufacturer notes

    /// <summary>Adds an empty manufacturer note (no make yet, all models).</summary>
    [RelayCommand]
    public void AddManufacturerNote()
    {
        var note = new ManufacturerNote();
        _walkthrough.ManufacturerNotes.Add(note);
        ManufacturerNotes.Add(new ManufacturerNoteRowViewModel(note, OnEdited, _context));
        OnEdited();
    }

    /// <summary>Removes a manufacturer note row.</summary>
    [RelayCommand]
    public void RemoveManufacturerNote(ManufacturerNoteRowViewModel? row)
    {
        var index = row is null ? -1 : ManufacturerNotes.IndexOf(row);
        if (index < 0) return;
        _walkthrough.ManufacturerNotes.RemoveAt(index);
        ManufacturerNotes.RemoveAt(index);
        CancelRemove();
        OnEdited();
    }

    // ------------------------------------------------------------------ remove questions (finding 12)

    // A remove in the walkthrough editor asks first: the whole-draft Undo does not reach a library test's walkthrough, so a
    // removed step, row or picture could not always be brought back. One question is open at a time; the strip under the list
    // it belongs to shows it, and its destructive button runs the same Remove command as before.

    /// <summary>The equipment row waiting for the Remove question's answer, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingRemoveEquipment))]
    private WalkthroughTextRowViewModel? _pendingEquipment;

    /// <summary>The note row waiting for the Remove question's answer, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingRemoveNote))]
    private WalkthroughTextRowViewModel? _pendingNote;

    /// <summary>The manufacturer note row waiting for the Remove question's answer, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingRemoveManufacturerNote))]
    private ManufacturerNoteRowViewModel? _pendingManufacturerNote;

    /// <summary>The step waiting for the Remove question's answer, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingRemoveStep))]
    private WalkthroughStepViewModel? _pendingStep;

    /// <summary>The step whose picture waits for the Remove Picture question's answer, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingRemovePicture))]
    private WalkthroughStepViewModel? _pendingPicture;

    /// <summary>The text of the open Remove question; empty when none is open.</summary>
    [ObservableProperty]
    private string _removeConfirmText = string.Empty;

    public bool IsConfirmingRemoveEquipment => PendingEquipment is not null;
    public bool IsConfirmingRemoveNote => PendingNote is not null;
    public bool IsConfirmingRemoveManufacturerNote => PendingManufacturerNote is not null;
    public bool IsConfirmingRemoveStep => PendingStep is not null;
    public bool IsConfirmingRemovePicture => PendingPicture is not null;

    /// <summary>Asks before removing an equipment row.</summary>
    [RelayCommand]
    public void AskRemoveEquipment(WalkthroughTextRowViewModel? row)
    {
        if (row is null || !Equipment.Contains(row)) return;
        CancelRemove();
        RemoveConfirmText = $"Remove {Quoted(row.Text, "this empty row")} from Equipment?";
        PendingEquipment = row;
    }

    /// <summary>Asks before removing a note row.</summary>
    [RelayCommand]
    public void AskRemoveNote(WalkthroughTextRowViewModel? row)
    {
        if (row is null || !Notes.Contains(row)) return;
        CancelRemove();
        RemoveConfirmText = $"Remove {Quoted(row.Text, "this empty note")} from Notes?";
        PendingNote = row;
    }

    /// <summary>Asks before removing a manufacturer note row.</summary>
    [RelayCommand]
    public void AskRemoveManufacturerNote(ManufacturerNoteRowViewModel? row)
    {
        if (row is null || !ManufacturerNotes.Contains(row)) return;
        CancelRemove();
        RemoveConfirmText = $"Remove the manufacturer note for {Quoted(row.Make, "no make")}, {row.ModelText}?";
        PendingManufacturerNote = row;
    }

    /// <summary>Asks before removing a step (the selected one when none is given).</summary>
    [RelayCommand]
    public void AskRemoveStep(WalkthroughStepViewModel? step)
    {
        step ??= SelectedStep;
        if (step is null || !Steps.Contains(step)) return;
        CancelRemove();
        RemoveConfirmText = $"Remove step {step.Number}? Its text, picture and caption go with it.";
        PendingStep = step;
    }

    /// <summary>Asks before removing a step's picture and caption.</summary>
    [RelayCommand]
    public void AskRemovePicture(WalkthroughStepViewModel? step)
    {
        if (step is null || !Steps.Contains(step) || !step.HasImage) return;
        CancelRemove();
        RemoveConfirmText = $"Remove the picture and caption of step {step.Number}?";
        PendingPicture = step;
    }

    /// <summary>Removes a step's picture and caption (the Remove Picture answer).</summary>
    [RelayCommand]
    public void RemovePicture(WalkthroughStepViewModel? step)
    {
        if (step is null) return;
        if (ReferenceEquals(PendingPicture, step)) CancelRemove();
        step.RemoveImage();
    }

    /// <summary>Closes the open Remove question without removing anything.</summary>
    [RelayCommand]
    public void CancelRemove()
    {
        PendingEquipment = null;
        PendingNote = null;
        PendingManufacturerNote = null;
        PendingStep = null;
        PendingPicture = null;
        RemoveConfirmText = string.Empty;
    }

    private static string Quoted(string? text, string empty) =>
        string.IsNullOrWhiteSpace(text) ? empty : "\u201C" + (text.Length > 60 ? text[..60] + "\u2026" : text) + "\u201D";

    // ------------------------------------------------------------------ helpers

    private WalkthroughStepViewModel CreateStep(WalkthroughStep step)
    {
        var vm = new WalkthroughStepViewModel(step, OnEdited, ImageStore);
        vm.ImageRejected += OnStepImageRejected;
        return vm;
    }

    private void OnStepImageRejected(string message) => ImageRejected?.Invoke(message);

    private void OnEdited() => _changed();

    private void StepsChanged()
    {
        Renumber();
        OnPropertyChanged(nameof(HasSteps));
        OnPropertyChanged(nameof(StepCountText));
    }

    private void Renumber()
    {
        for (var i = 0; i < Steps.Count; i++) Steps[i].Number = i + 1;
    }

    private void AddRow(List<string> model, ObservableCollection<WalkthroughTextRowViewModel> rows)
    {
        model.Add(string.Empty);
        rows.Add(new WalkthroughTextRowViewModel(model, rows, string.Empty, OnEdited));
        OnEdited();
    }

    private void RemoveRow(List<string> model, ObservableCollection<WalkthroughTextRowViewModel> rows, WalkthroughTextRowViewModel? row)
    {
        var index = row is null ? -1 : rows.IndexOf(row);
        if (index < 0) return;
        model.RemoveAt(index);
        rows.RemoveAt(index);
        CancelRemove();
        OnEdited();
    }

    private void MoveRow(List<string> model, ObservableCollection<WalkthroughTextRowViewModel> rows, WalkthroughTextRowViewModel? row, int direction)
    {
        var from = row is null ? -1 : rows.IndexOf(row);
        var to = from + direction;
        if (from < 0 || to < 0 || to >= rows.Count) return;
        var text = model[from];
        model.RemoveAt(from);
        model.Insert(to, text);
        rows.Move(from, to);
        OnEdited();
    }
}
