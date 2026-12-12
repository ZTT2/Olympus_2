using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>Which part of the test report template a property field edits: a block's own property, a page setting or a style setting.</summary>
public enum PropertyScope
{
    /// <summary>A property of the selected block (<c>LayoutEditor.SetProp</c>).</summary>
    Block,

    /// <summary>A page setting: paper size, orientation, margins, font or base size (<c>LayoutEditor.SetPage</c>).</summary>
    Page,

    /// <summary>A style setting: accent colour or table stripe (<c>LayoutEditor.SetStyle</c>).</summary>
    Style
}

/// <summary>One entry of a picker in the properties pane (a suite test or a suite section, or the "(none)" entry).</summary>
/// <param name="Value">The stored id or name; null for "(none)".</param>
/// <param name="Display">The text the picker shows.</param>
/// <param name="NotInSuite">True when the stored value is one the template's suite does not have (the entry says so).</param>
public sealed record PickerOptionViewModel(string? Value, string Display, bool NotInSuite)
{
    /// <summary>The text a picker shows for this entry.</summary>
    public override string ToString() => Display;
}

/// <summary>One tick box of a multi-choice field (a summary table column or a suite section). A column can be moved up or down.</summary>
public sealed class ChoiceOptionViewModel : ObservableObject
{
    private readonly PropertyFieldViewModel _field;
    private bool _isChecked;

    internal ChoiceOptionViewModel(PropertyFieldViewModel field, string name, string display, bool isChecked, bool canMove)
    {
        _field = field;
        Name = name;
        Display = display;
        _isChecked = isChecked;
        CanMove = canMove;
        MoveUpCommand = new RelayCommand(() => field.MoveOption(this, -1));
        MoveDownCommand = new RelayCommand(() => field.MoveOption(this, 1));
    }

    /// <summary>The stored name of the choice.</summary>
    public string Name { get; }

    /// <summary>The text shown next to the tick box.</summary>
    public string Display { get; }

    /// <summary>True when the pane shows the Move Up and Move Down buttons for this choice.</summary>
    public bool CanMove { get; }

    /// <summary>Moves this choice one place up the list.</summary>
    public IRelayCommand MoveUpCommand { get; }

    /// <summary>Moves this choice one place down the list.</summary>
    public IRelayCommand MoveDownCommand { get; }

    /// <summary>True when the choice is ticked; changing it edits the block.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            OnPropertyChanged();
            _field.OptionsChanged();
        }
    }
}

/// <summary>One line of a list field (a signature line).</summary>
public sealed class TextLineViewModel : ObservableObject
{
    private readonly PropertyFieldViewModel _field;
    private string _text;

    internal TextLineViewModel(PropertyFieldViewModel field, string text)
    {
        _field = field;
        _text = text;
        RemoveCommand = new RelayCommand(() => field.RemoveLine(this));
    }

    /// <summary>The line's text (token text for a token list); changing it edits the block.</summary>
    public string Text
    {
        get => _text;
        set
        {
            var v = value ?? string.Empty;
            if (_text == v) return;
            _text = v;
            OnPropertyChanged();
            _field.LinesChanged();
        }
    }

    /// <summary>Removes this line.</summary>
    public IRelayCommand RemoveCommand { get; }
}

/// <summary>One row of an info panel: a label and a value that may hold tokens.</summary>
public sealed class InfoRowViewModel : ObservableObject
{
    private readonly PropertyFieldViewModel _field;
    private string _label;
    private string _value;

    internal InfoRowViewModel(PropertyFieldViewModel field, string label, string value)
    {
        _field = field;
        _label = label;
        _value = value;
        RemoveCommand = new RelayCommand(() => field.RemoveRow(this));
    }

    /// <summary>The row's label; changing it edits the block.</summary>
    public string Label
    {
        get => _label;
        set
        {
            var v = value ?? string.Empty;
            if (_label == v) return;
            _label = v;
            OnPropertyChanged();
            _field.RowsChanged();
        }
    }

    /// <summary>The row's value (token text); changing it edits the block.</summary>
    public string Value
    {
        get => _value;
        set
        {
            var v = value ?? string.Empty;
            if (_value == v) return;
            _value = v;
            OnPropertyChanged();
            _field.RowsChanged();
        }
    }

    /// <summary>Removes this row.</summary>
    public IRelayCommand RemoveCommand { get; }
}

/// <summary>
/// One field of the properties pane, built from one <see cref="PropertyDescription"/> of the block catalogue (or one page or style setting).
/// What it shows depends on its <see cref="Kind"/>; every change builds the JSON value for the property and hands it to the pane's view model,
/// which calls <see cref="LayoutEditor"/> and applies the edit to the open draft. A refused edit is read back, so the field shows the stored value.
/// </summary>
public sealed class PropertyFieldViewModel : ObservableObject
{
    /// <summary>The text a picker shows for "no test" or "no section".</summary>
    public const string NoneText = "(none)";

    private const string NotInSuiteSuffix = " (not in this suite)";

    private readonly BlockPropertiesViewModel _owner;
    private readonly PropertyDescription _description;
    private bool _loading;
    private string _text = string.Empty;
    private bool _flag;
    private double? _number;
    private string? _selected;
    private PickerOptionViewModel? _picker;
    private string _imagePath = string.Empty;

    internal PropertyFieldViewModel(BlockPropertiesViewModel owner, PropertyDescription description, PropertyScope scope)
    {
        _owner = owner;
        _description = description;
        Name = description.Name;
        Label = description.Label;
        Kind = description.Kind;
        Min = description.Min;
        Max = description.Max;
        Scope = scope;
        Choices = description.Choices ?? Array.Empty<string>();
        ChooseImageCommand = new AsyncRelayCommand(ChooseImageAsync);
        RemoveImageCommand = new RelayCommand(() => Commit(null));
        AddLineCommand = new RelayCommand(AddLine);
        AddRowCommand = new RelayCommand(AddRow);
    }

    /// <summary>The property's name in the block (for example <c>text</c>) or the page or style setting's name.</summary>
    public string Name { get; }

    /// <summary>The field's label, in sentence case.</summary>
    public string Label { get; }

    /// <summary>What kind of editor the property needs.</summary>
    public PropertyKind Kind { get; }

    /// <summary>The smallest number the field accepts; null for no lower limit.</summary>
    public double? Min { get; }

    /// <summary>The largest number the field accepts; null for no upper limit.</summary>
    public double? Max { get; }

    /// <summary>Whether this field edits a block property, a page setting or a style setting.</summary>
    public PropertyScope Scope { get; }

    /// <summary>The block properties that set how a block looks rather than what it prints; they go under the Style heading (RPT-08).</summary>
    private static readonly HashSet<string> StyleNames = new(StringComparer.Ordinal)
    {
        "align", "bandColor", "color", "compact", "height", "italic", "letterSpacing", "semibold", "shadeBlanks", "size",
        "statusColor", "style", "testColor", "thickness", "width", "widths"
    };

    /// <summary>The heading the field sits under in the properties pane (RPT-08): Content or Style for a block, Page or Style for the page settings.</summary>
    public string Group => Scope switch
    {
        PropertyScope.Page => "Page",
        PropertyScope.Style => "Style",
        _ => StyleNames.Contains(Name) ? "Style" : "Content"
    };

    /// <summary>True for the first field of its group: the pane shows the group's heading above it.</summary>
    public bool ShowsGroupHeading { get; internal set; }

    private string _error = string.Empty;

    /// <summary>Why the last value typed into this field was refused, shown under the field; empty when it was not.</summary>
    public string Error
    {
        get => _error;
        internal set
        {
            if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    /// <summary>True when <see cref="Error"/> has text.</summary>
    public bool HasError => _error.Length > 0;

    /// <summary>The fixed list a choice field picks from.</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>The tick boxes of a multi-choice field (summary table columns, or suite sections).</summary>
    public ObservableCollection<ChoiceOptionViewModel> Options { get; } = new();

    /// <summary>The lines of a list field.</summary>
    public ObservableCollection<TextLineViewModel> Lines { get; } = new();

    /// <summary>The rows of a rows field (an info panel).</summary>
    public ObservableCollection<InfoRowViewModel> Rows { get; } = new();

    /// <summary>The entries of a test or section picker, "(none)" first.</summary>
    public ObservableCollection<PickerOptionViewModel> PickerOptions { get; } = new();

    /// <summary>Opens the file picker and stores the chosen picture (picture field).</summary>
    public IAsyncRelayCommand ChooseImageCommand { get; }

    /// <summary>Clears the picture (Remove Picture).</summary>
    public IRelayCommand RemoveImageCommand { get; }

    /// <summary>Adds an empty line to a list field.</summary>
    public IRelayCommand AddLineCommand { get; }

    /// <summary>Adds an empty row to a rows field.</summary>
    public IRelayCommand AddRowCommand { get; }

    /// <summary>True for a one-line text field (text, token text and widths).</summary>
    public bool IsText => Kind is PropertyKind.Text or PropertyKind.TokenText or PropertyKind.Widths;

    /// <summary>True for a number field (whole number or number).</summary>
    public bool IsNumber => Kind is PropertyKind.Integer or PropertyKind.Number;

    /// <summary>True for a tick (the label is the tick box's own text).</summary>
    public bool IsFlag => Kind == PropertyKind.Boolean;

    /// <summary>True for a choice from a fixed list.</summary>
    public bool IsChoice => Kind == PropertyKind.Choice;

    /// <summary>True for a chosen, ordered subset of a fixed list (checkbox list with Move Up and Move Down).</summary>
    public bool IsOrderedChoices => Kind == PropertyKind.OrderedChoices;

    /// <summary>True for the readings block's list of sections (checkbox list; none ticked means all sections).</summary>
    public bool IsMultiSection => Kind == PropertyKind.Section && Name == "sections";

    /// <summary>True when the field is a checkbox list.</summary>
    public bool IsOptionList => IsOrderedChoices || IsMultiSection;

    /// <summary>True for a list of text lines.</summary>
    public bool IsList => Kind is PropertyKind.TextList or PropertyKind.TokenTextList;

    /// <summary>True for rows of label and token text.</summary>
    public bool IsRows => Kind == PropertyKind.InfoRows;

    /// <summary>True for a template picture.</summary>
    public bool IsImage => Kind == PropertyKind.ImagePath;

    /// <summary>True for a picker: a suite test, or one suite section.</summary>
    public bool IsPicker => Kind is PropertyKind.TestId or PropertyKind.Snippet || (Kind == PropertyKind.Section && !IsMultiSection);

    /// <summary>True when the pane shows the label above the editor (a tick shows it as its own text).</summary>
    public bool ShowsLabel => !IsFlag;

    /// <summary>True when the number field has a lower or an upper limit.</summary>
    public bool HasRange => IsNumber && (Min.HasValue || Max.HasValue);

    /// <summary>The limits of a number field in words, such as "1 to 3".</summary>
    public string RangeText => (Min, Max) switch
    {
        ({ } lo, { } hi) => $"{Format(lo)} to {Format(hi)}",
        ({ } lo, null) => $"At least {Format(lo)}",
        (null, { } hi) => $"At most {Format(hi)}",
        _ => string.Empty
    };

    /// <summary>The text of a text field; a widths field holds numbers separated by commas. Changing it edits the block.</summary>
    public string Text
    {
        get => _text;
        set
        {
            var v = value ?? string.Empty;
            if (_text == v) return;
            _text = v;
            OnPropertyChanged();
            if (_loading) return;
            if (Kind == PropertyKind.Widths) CommitWidths();
            else Commit(JsonValue.Create(v));
        }
    }

    /// <summary>The value of a tick field. Changing it edits the block.</summary>
    public bool Flag
    {
        get => _flag;
        set
        {
            if (_flag == value) return;
            _flag = value;
            OnPropertyChanged();
            if (!_loading) Commit(JsonValue.Create(value));
        }
    }

    /// <summary>The value of a number field; null when it is empty (the catalogue default then applies). A value outside <see cref="Min"/> and <see cref="Max"/> is refused.</summary>
    public double? Number
    {
        get => _number;
        set
        {
            if (Nullable.Equals(_number, value)) return;
            _number = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NumberText));
            if (!_loading) CommitNumber();
        }
    }

    /// <summary>The number as the user types it (empty when there is no value). Text that is not a number is refused.</summary>
    public string NumberText
    {
        get => _number is { } n ? Format(n, CultureInfo.CurrentCulture) : string.Empty;
        set
        {
            var text = value?.Trim() ?? string.Empty;
            if (text.Length == 0)
            {
                Number = null;
                return;
            }

            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var n)
                && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
            {
                _owner.Report($"{Label} must be a number.", this);
                OnPropertyChanged();
                return;
            }

            Number = n;
            OnPropertyChanged();
        }
    }

    /// <summary>The picked entry of a choice field. Changing it edits the block.</summary>
    public string? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            OnPropertyChanged();
            if (!_loading && value is not null) Commit(JsonValue.Create(value));
        }
    }

    /// <summary>The picked entry of a test or section picker. Changing it edits the block ("(none)" removes the property).</summary>
    public PickerOptionViewModel? SelectedPicker
    {
        get => _picker;
        set
        {
            if (value is null || Equals(_picker, value)) return;   // a picker clearing its selection while its list is rebuilt is not an edit
            _picker = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NotInSuite));
            if (!_loading && value is not null) Commit(value.Value is null ? null : JsonValue.Create(value.Value));
        }
    }

    /// <summary>True when the stored test or section is one the template's suite does not have (the pane shows a note).</summary>
    public bool NotInSuite => _picker?.NotInSuite == true;

    /// <summary>The file name of the stored picture, or "No picture".</summary>
    public string ImageName => HasImage ? Path.GetFileName(_imagePath.Replace('\\', '/')) : "No picture";

    /// <summary>True when the block has a picture.</summary>
    public bool HasImage => _imagePath.Length > 0;

    /// <summary>True when the block has no picture.</summary>
    public bool NoImage => !HasImage;

    // ------------------------------------------------------------------ reading the stored value

    /// <summary>Reads the field's value again from <paramref name="source"/> (the selected block, or the page and style settings) without editing anything.</summary>
    internal void Refresh(ReportBlock source)
    {
        _loading = true;
        try
        {
            switch (Kind)
            {
                case PropertyKind.Text or PropertyKind.TokenText:
                    SetText(source.Str(Name) ?? string.Empty);
                    break;
                case PropertyKind.Widths:
                    SetText(string.Join(", ", source.Numbers(Name).Select(n => Format(n))));
                    break;
                case PropertyKind.Integer or PropertyKind.Number:
                    var number = source.Num(Name);
                    if (!Nullable.Equals(_number, number))
                    {
                        _number = number;
                        OnPropertyChanged(nameof(Number));
                        OnPropertyChanged(nameof(NumberText));
                    }
                    break;
                case PropertyKind.Boolean:
                    var flag = source.Flag(Name);
                    if (_flag != flag)
                    {
                        _flag = flag;
                        OnPropertyChanged(nameof(Flag));
                    }
                    break;
                case PropertyKind.Choice:
                    var selected = source.Str(Name);
                    if (_selected != selected)
                    {
                        _selected = selected;
                        OnPropertyChanged(nameof(Selected));
                    }
                    break;
                case PropertyKind.OrderedChoices:
                    RefreshOrdered(source.Strings(Name));
                    break;
                case PropertyKind.TextList or PropertyKind.TokenTextList:
                    RefreshLines(source.Strings(Name));
                    break;
                case PropertyKind.InfoRows:
                    RefreshRows(source.Rows(Name));
                    break;
                case PropertyKind.ImagePath:
                    var path = source.Str(Name) ?? string.Empty;
                    if (_imagePath != path)
                    {
                        _imagePath = path;
                        OnPropertyChanged(nameof(ImageName));
                        OnPropertyChanged(nameof(HasImage));
                        OnPropertyChanged(nameof(NoImage));
                    }
                    break;
                case PropertyKind.TestId:
                    RefreshPicker(source.Str(Name), _owner.Host.TestChoices.Select(t => new PickerOptionViewModel(t.Id, t.Name, false)));
                    break;
                case PropertyKind.Section when IsMultiSection:
                    RefreshSections(source.Strings(Name));
                    break;
                case PropertyKind.Snippet:
                    RefreshPicker(source.Str(Name), ReportSnippets.List().Select(s => new PickerOptionViewModel(s.Name, s.Name, false)));
                    break;
                case PropertyKind.Section:
                    RefreshPicker(source.Str(Name), _owner.Host.SectionChoices.Select(s => new PickerOptionViewModel(s, s, false)));
                    break;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void SetText(string value)
    {
        if (_text == value) return;
        _text = value;
        OnPropertyChanged(nameof(Text));
    }

    private void RefreshOrdered(IReadOnlyList<string> stored)
    {
        var names = stored.Where(s => Choices.Contains(s)).Concat(Choices.Where(c => !stored.Contains(c))).Distinct().ToList();
        var wanted = names.Select(n => (n, Capitalise(n), stored.Contains(n))).ToList();
        FillOptions(wanted, canMove: true);
    }

    private void RefreshSections(IReadOnlyList<string> stored)
    {
        var all = _owner.Host.SectionChoices.ToList();
        var wanted = all.Select(s => (s, s, stored.Contains(s)))
            .Concat(stored.Where(s => !all.Contains(s)).Distinct().Select(s => (s, s + NotInSuiteSuffix, true)))
            .ToList();
        FillOptions(wanted, canMove: false);
    }

    private void FillOptions(List<(string Name, string Display, bool IsChecked)> wanted, bool canMove)
    {
        var current = Options.Select(o => (o.Name, o.Display, o.IsChecked)).ToList();
        if (current.SequenceEqual(wanted)) return;
        Options.Clear();
        foreach (var (name, display, isChecked) in wanted) Options.Add(new ChoiceOptionViewModel(this, name, display, isChecked, canMove));
    }

    private void RefreshLines(IReadOnlyList<string> stored)
    {
        if (Lines.Select(l => l.Text).SequenceEqual(stored)) return;
        Lines.Clear();
        foreach (var line in stored) Lines.Add(new TextLineViewModel(this, line));
    }

    private void RefreshRows(IReadOnlyList<JsonObject> stored)
    {
        var wanted = stored.Select(r => (Label: AsText(r["label"]), Value: AsText(r["value"]))).ToList();
        if (Rows.Select(r => (r.Label, r.Value)).SequenceEqual(wanted)) return;
        Rows.Clear();
        foreach (var (label, value) in wanted) Rows.Add(new InfoRowViewModel(this, label, value));
    }

    private void RefreshPicker(string? stored, IEnumerable<PickerOptionViewModel> choices)
    {
        var options = new List<PickerOptionViewModel> { new(null, NoneText, false) };
        options.AddRange(choices);
        if (!string.IsNullOrEmpty(stored) && options.All(o => o.Value != stored))
            options.Add(new PickerOptionViewModel(stored, stored + NotInSuiteSuffix, true));

        var rebuilt = !PickerOptions.SequenceEqual(options);
        if (rebuilt)
        {
            PickerOptions.Clear();
            foreach (var option in options) PickerOptions.Add(option);
        }

        // The picker must hold one of its own items, so the picked entry is taken from the collection.
        var key = string.IsNullOrEmpty(stored) ? null : stored;
        var picked = PickerOptions.First(o => o.Value == key);
        if (rebuilt || !ReferenceEquals(_picker, picked))
        {
            _picker = picked;
            OnPropertyChanged(nameof(SelectedPicker));
            OnPropertyChanged(nameof(NotInSuite));
        }
    }

    // ------------------------------------------------------------------ editing

    private void Commit(JsonNode? value)
    {
        if (_loading) return;
        _owner.CommitField(this, value);
    }

    private void CommitNumber()
    {
        if (_number is not { } n)
        {
            Commit(null);
            return;
        }

        if (double.IsNaN(n) || double.IsInfinity(n))
        {
            Refuse($"{Label} must be a number.");
            return;
        }

        // The shared rule (whole number, range) refuses here first, so the stored value is put back into the field.
        if (PropertyRules.Check(_description, JsonValue.Create(n)) is { } problem)
        {
            Refuse(problem);
            return;
        }

        Commit(Kind == PropertyKind.Integer ? JsonValue.Create((int)n) : JsonValue.Create(n));
    }

    private void CommitWidths()
    {
        var numbers = new List<double>();
        foreach (var part in _text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
            {
                Refuse($"{Label} must be numbers separated by commas, such as 1, 2.");
                return;
            }
            numbers.Add(n);
        }

        Commit(new JsonArray(numbers.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray()));
    }

    /// <summary>Reports a refused value and puts the stored value back into the field.</summary>
    private void Refuse(string message)
    {
        _owner.Report(message, this);
        _owner.Reload();
    }

    /// <summary>A tick box of a checkbox list changed.</summary>
    internal void OptionsChanged()
    {
        if (_loading) return;
        var names = Options.Where(o => o.IsChecked).Select(o => o.Name).ToList();
        Commit(IsMultiSection && names.Count == 0 ? null : StringArray(names));
    }

    /// <summary>Moves a choice of an ordered list by <paramref name="delta"/> places.</summary>
    internal void MoveOption(ChoiceOptionViewModel option, int delta)
    {
        var from = Options.IndexOf(option);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Options.Count) return;
        Options.Move(from, to);
        OptionsChanged();
    }

    private void AddLine()
    {
        Lines.Add(new TextLineViewModel(this, string.Empty));
        LinesChanged();
    }

    internal void RemoveLine(TextLineViewModel line)
    {
        if (Lines.Remove(line)) LinesChanged();
    }

    internal void LinesChanged()
    {
        if (_loading) return;
        Commit(StringArray(Lines.Select(l => l.Text).ToList()));
    }

    private void AddRow()
    {
        Rows.Add(new InfoRowViewModel(this, string.Empty, string.Empty));
        RowsChanged();
    }

    internal void RemoveRow(InfoRowViewModel row)
    {
        if (Rows.Remove(row)) RowsChanged();
    }

    internal void RowsChanged()
    {
        if (_loading) return;
        var array = new JsonArray();
        foreach (var row in Rows) array.Add(new JsonObject { ["label"] = JsonValue.Create(row.Label), ["value"] = JsonValue.Create(row.Value) });
        Commit(array);
    }

    private async Task ChooseImageAsync()
    {
        if (_owner.PickImageFile is not { } pick || !_owner.CanEdit) return;
        var file = await pick();
        if (string.IsNullOrEmpty(file)) return;

        var bytes = await _owner.ReadPictureFileAsync(file);
        var stored = bytes is null ? null : await _owner.ImageStore.AddAsync(bytes, CancellationToken.None);
        if (stored is null)
        {
            _owner.Report(BlockPropertiesViewModel.PictureRejectedMessage, this);
            return;
        }

        Commit(JsonValue.Create(stored));
    }

    private static JsonNode StringArray(IEnumerable<string> values) =>
        new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    private static string AsText(JsonNode? node) =>
        node is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToString()) : string.Empty;

    private static string Capitalise(string name) => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];

    private static string Format(double value, CultureInfo? culture = null) =>
        value.ToString("0.####", culture ?? CultureInfo.InvariantCulture);
}

