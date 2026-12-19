using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>LongText is a text of several lines (a list of points, the facts of an incident).</summary>
public enum FieldKind { Text, Date, Choice, LongText }

/// <summary>One input of a compliance tab's form. A Choice shows <see cref="Choices"/> and keeps the chosen text in <see cref="Text"/>.</summary>
public sealed partial class ComplianceField : ObservableObject
{
    public ComplianceField(string label, FieldKind kind = FieldKind.Text, IReadOnlyList<string>? choices = null, string? hint = null)
    {
        Label = label;
        Kind = kind;
        _choices = choices ?? [];
        Hint = hint;
    }

    public string Label { get; }

    public FieldKind Kind { get; }

    private IReadOnlyList<string> _choices = [];

    /// <summary>The items of a Choice. Replaced only when they really differ; the chosen text stays when it is still in the list, else it is emptied (never another item).</summary>
    public IReadOnlyList<string> Choices
    {
        get => _choices;
        set
        {
            if (_choices.SequenceEqual(value)) return;
            var kept = Text;
            _choices = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasChoices));
            OnPropertyChanged(nameof(ChoicePlaceholder));
            if (Kind != FieldKind.Choice) return;
            if (kept is { Length: > 0 } && value.Contains(kept)) Text = kept;
            else if (StartsEmpty || kept is { Length: > 0 }) Text = "";
        }
    }

    public bool HasChoices => Choices.Count > 0;

    /// <summary>What an empty list says it needs. Set where the first item is made somewhere else than the page itself.</summary>
    public string? EmptyChoices { get; init; }

    public string ChoicePlaceholder => HasChoices ? "Choose" : EmptyChoices ?? $"No {Label.ToLowerInvariant()} to choose yet. Add one first.";

    public string? Hint { get; }

    /// <summary>A choice that is never picked for the person (a site, a person): it stays empty until chosen, unless the list holds one only. What was chosen stays after a save.</summary>
    public bool StartsEmpty { get; init; }

    public bool IsText => Kind == FieldKind.Text;

    public bool IsLongText => Kind == FieldKind.LongText;

    public bool IsDate => Kind == FieldKind.Date;

    public bool IsChoice => Kind == FieldKind.Choice;

    public bool HasHint => !string.IsNullOrEmpty(Hint);

    [ObservableProperty] private string? _text = "";

    [ObservableProperty] private DateTime? _date;

    public void Clear()
    {
        if (StartsEmpty) Text = Choices.Count == 1 ? Choices[0] : Text is { Length: > 0 } kept && Choices.Contains(kept) ? kept : "";
        else Text = Kind == FieldKind.Choice ? Choices.FirstOrDefault() : "";
        Date = null;
    }
}

/// <summary>A button on a line (Confirm, Exclude, Done): its command already refreshes the tab.</summary>
public sealed record ComplianceAction(string Label, System.Windows.Input.ICommand Command);

/// <summary>One line of a tab's results panel (B3 G4): a title, a detail, a status pill with its tone and an optional button.</summary>
public sealed record ComplianceResult(string Title, string Detail, string Status = "", string Tone = "Neutral", ComplianceAction? Action = null)
{
    public bool HasStatus => Status.Length > 0;

    public bool HasAction => Action is not null;

    public bool HasDetail => Detail.Length > 0;
}

/// <summary>
/// What a tab works out for the line being changed (B3 G4: an incident's deadlines and steps, an implant's conditions against each magnet, a technique
/// chart's doses), shown above the form with an optional picture and buttons.
/// </summary>
public sealed record CompliancePanel(string Title, string? Lead, IReadOnlyList<ComplianceResult> Lines, IReadOnlyList<ComplianceAction>? Actions = null,
    Avalonia.Media.Imaging.Bitmap? Picture = null)
{
    public bool HasLead => !string.IsNullOrEmpty(Lead);

    public IReadOnlyList<ComplianceAction> Buttons => Actions ?? [];

    public bool HasPicture => Picture is not null;
}

/// <summary>One line of a tab's list: a title, a detail, a status pill with its tone (Ok, Warn, Bad, Info, Neutral) and the record it stands for.</summary>
public sealed record ComplianceRow(int Id, string Title, string Detail, string Status, string Tone, bool IsChild = false, IReadOnlyList<ComplianceAction>? Actions = null, bool NoEdit = false, bool NoDelete = false)
{
    public bool HasStatus => Status.Length > 0;

    public IReadOnlyList<ComplianceAction> Buttons => Actions ?? [];

    public bool CanEdit => !NoEdit;

    public bool CanDelete => !NoDelete;

    public Avalonia.Thickness Indent => IsChild ? new Avalonia.Thickness(28, 0, 0, 0) : new Avalonia.Thickness(0);
}

/// <summary>
/// One tab of the Compliance page (QoL D4): a short lead that says what the tab is for, a list, an empty state that says what to do first, and one form to add or change a
/// line. A tab reads and writes only through its model class, which checks who may; this class never reaches the database itself. A refusal or a bad value shows as
/// <see cref="ErrorMessage"/>, never as an unhandled error.
/// </summary>
public abstract partial class ComplianceTabViewModel : ViewModelBase
{
    protected ComplianceTabViewModel(string title) => Title = title;

    public string Title { get; }

    /// <summary>What the tab is for, in one or two sentences.</summary>
    public abstract string Lead { get; }

    /// <summary>What to do first when the list is empty.</summary>
    public abstract string EmptyText { get; }

    public ObservableCollection<ComplianceRow> Rows { get; } = [];

    public ObservableCollection<ComplianceField> Fields { get; } = [];

    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty] private string _summary = "";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SaveText))] private ComplianceRow? _editing;

    public bool IsEditing => Editing is not null;

    public string SaveText => IsEditing ? "Save Changes" : "Add";

    public bool HasNoRows => Rows.Count == 0;

    /// <summary>The results of the line being changed (null: none). A tab sets it in <see cref="Fill"/>; it goes when the change ends.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPanel))] private CompliancePanel? _panel;

    public bool HasPanel => Panel is not null;

    /// <summary>
    /// True when a saved line stays open in the form with its results (a technique chart, an incident): a new line opens too when <see cref="Add"/>
    /// set <see cref="Added"/>.
    /// </summary>
    protected virtual bool StaysOpenAfterSave => false;

    /// <summary>The id of the line <see cref="Add"/> made, for <see cref="StaysOpenAfterSave"/>.</summary>
    protected int? Added { get; set; }

    /// <summary>True once this section has read its rows since the last <see cref="Invalidate"/>.</summary>
    public bool IsLoaded { get; private set; }

    public void Invalidate() => IsLoaded = false;

    public void EnsureLoaded()
    {
        if (!IsLoaded) Reload();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAttention), nameof(AttentionText), nameof(AttentionTone))]
    private int _attentionCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AttentionTone))]
    private bool _hasSevereAttention;

    [ObservableProperty] private bool _isSelected;

    public bool HasAttention => AttentionCount > 0;
    public string AttentionText => AttentionCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string AttentionTone => HasSevereAttention ? "Bad" : "Warn";

    /// <summary>The site group chosen on the page, null for all sites; set by the page.</summary>
    public IReadOnlySet<int>? Sites { get; set; }

    public virtual bool CanAdd => true;

    /// <summary>A second list shown under this one (the badge rights under the badge results), or null.</summary>
    public virtual ComplianceTabViewModel? Below => null;

    /// <summary>The import of a vendor report (the badge results), or null.</summary>
    public virtual BadgeImportPanelViewModel? ImportPanel => null;

    /// <summary>The defect measurement of the lead apron being changed (B5.30), or null.</summary>
    public virtual ApronDefectPanelViewModel? DefectPanel => null;

    /// <summary>The state form mapper and filler (Q50), or null.</summary>
    public virtual StateFormPanelViewModel? FormPanel => null;

    /// <summary>The physicist qualification letter (B3.05), or null.</summary>
    public virtual QualificationLetterPanelViewModel? LetterPanel => null;

    /// <summary>The photos of the line being changed (Q42), or null when the tab has none.</summary>
    public virtual RecordAttachmentListViewModel? Photos => null;

    /// <summary>Text of an export button (for example a PDF of the reject list); null when the tab has none.</summary>
    public virtual string? ExportText => null;

    public bool CanExport => ExportText is not null;

    protected virtual Task<string?> ExportAsync(Avalonia.Controls.Control? anchor) => Task.FromResult<string?>(null);

    [RelayCommand]
    private async Task Export(Avalonia.Controls.Control? anchor)
    {
        ErrorMessage = null;
        try { await ExportAsync(anchor); }
        catch (UnauthorizedAccessException ex) { ErrorMessage = ex.Message; }
        catch (InvalidOperationException ex) { ErrorMessage = ex.Message; }
        catch (IOException ex) { ErrorMessage = "Could not save the file: " + ex.Message; }
    }

    /// <summary>Why the form is hidden for this account (null when it shows).</summary>
    public virtual string? FormRefusal => null;

    public bool ShowForm => FormRefusal is null && CanAdd;

    protected abstract IEnumerable<ComplianceRow> Read();

    protected abstract void Add();

    protected abstract void Change(ComplianceRow row);

    protected abstract void Remove(ComplianceRow row);

    /// <summary>Puts a row's values into the form for a change.</summary>
    protected abstract void Fill(ComplianceRow row);

    public void Reload()
    {
        Try(() =>
        {
            var rows = Read().ToList();
            Rows.Clear();
            foreach (var row in rows) Rows.Add(row);
            IsLoaded = true;
            HasSevereAttention = Rows.Any(r => r.Tone == "Bad");
            AttentionCount = Rows.Count(r => r.Tone is "Bad" or "Warn");
            OnPropertyChanged(nameof(HasNoRows));
            Summary = Summarise(rows);
        }, clearError: false);
    }

    protected virtual string Summarise(IReadOnlyList<ComplianceRow> rows) => rows.Count == 0 ? "" : $"{rows.Count} line{(rows.Count == 1 ? "" : "s")}";

    [RelayCommand]
    private void Save()
    {
        Try(() =>
        {
            Added = null;
            var open = Editing?.Id;
            if (Editing is { } row) Change(row);
            else
            {
                Add();
                open = Added;
            }

            CancelEdit();
            Reload();
            if (StaysOpenAfterSave && open is { } id && Rows.FirstOrDefault(r => r.Id == id) is { } saved) Edit(saved);
        });
    }

    [RelayCommand]
    private void Edit(ComplianceRow? row)
    {
        if (row is null) return;
        Try(() =>
        {
            Fill(row);
            Editing = row;
        });
    }

    /// <summary>The question asked before a line goes (null: the line goes at once).</summary>
    protected virtual string? DeleteQuestion(ComplianceRow row) => null;

    /// <summary>The question that waits for Yes or No, and what Yes does (an import taken back, a result deleted).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAsking))] private string? _question;

    private Action? _onYes;

    public bool IsAsking => Question is not null;

    /// <summary>Asks <paramref name="text"/>; <paramref name="onYes"/> runs only after Yes.</summary>
    protected void Ask(string text, Action onYes)
    {
        Question = text;
        _onYes = onYes;
    }

    [RelayCommand]
    private void Yes()
    {
        var run = _onYes;
        (Question, _onYes) = (null, null);
        if (run is null) return;
        Try(() =>
        {
            run();
            Reload();
        });
    }

    [RelayCommand]
    private void No() => (Question, _onYes) = (null, null);

    [RelayCommand]
    private void Delete(ComplianceRow? row)
    {
        if (row is null) return;
        Try(() =>
        {
            Action go = () =>
            {
                Remove(row);
                if (Editing?.Id == row.Id) CancelEdit();
            };
            if (DeleteQuestion(row) is { } question) Ask(question, go);
            else
            {
                go();
                Reload();
            }
        });
    }


    [RelayCommand]
    private void CancelEdit()
    {
        Editing = null;
        Panel = null;
        foreach (var field in Fields) field.Clear();
    }

    /// <summary>Runs <paramref name="action"/> and shows a refusal or a bad value as the tab's message.</summary>
    protected void Try(Action action, bool clearError = true)
    {
        if (clearError) ErrorMessage = null;
        try
        {
            action();
        }
        catch (UnauthorizedAccessException ex) { ErrorMessage = ex.Message; }
        catch (ArgumentException ex) { ErrorMessage = ex.Message; }
        catch (InvalidOperationException ex) { ErrorMessage = ex.Message; }
    }

    /// <summary>A line button: runs <paramref name="action"/> (a refusal shows as the tab's message) and reads the tab again.</summary>
    protected ComplianceAction Act(string label, Action action) => new(label, new RelayCommand(() => Try(() =>
    {
        action();
        Reload();
        RefreshPanel();
    })));

    /// <summary>Fills the open line again after a button changed it, so its results panel follows (a line that went closes the form).</summary>
    protected void RefreshPanel()
    {
        if (Editing is not { } open) return;
        if (Rows.FirstOrDefault(r => r.Id == open.Id) is { } row)
        {
            Fill(row);
            Editing = row;
        }
        else CancelEdit();
    }

    /// <summary>A button that runs an async job (a PDF to save): a refusal shows as the tab's message.</summary>
    protected ComplianceAction ActAsync(string label, Func<Task> action) => new(label, new AsyncRelayCommand(async () =>
    {
        ErrorMessage = null;
        try { await action(); }
        catch (UnauthorizedAccessException ex) { ErrorMessage = ex.Message; }
        catch (ArgumentException ex) { ErrorMessage = ex.Message; }
        catch (InvalidOperationException ex) { ErrorMessage = ex.Message; }
        catch (IOException ex) { ErrorMessage = "Could not save the file: " + ex.Message; }
    }));

    protected ComplianceField Field(string name) => Fields.First(f => f.Label == name);

    protected string Text(string name) => Field(name).Text?.Trim() ?? "";

    protected DateTime? Date(string name) => Field(name).Date;

    /// <summary>The chosen site's id by name, for a tab whose lines belong to a site.</summary>
    protected static Dictionary<string, int> SiteNames(IEnumerable<int>? allowed, IReadOnlySet<int>? group)
    {
        var rows = Db.Query($"SELECT s.ID, IFNULL(s.SiteName, s.FacilityName) FROM Sites s WHERE {LiveRecords.Site("s")} ORDER BY 2 COLLATE NOCASE", r => (Id: r.Int(0) ?? 0, Name: r.Str(1) ?? ""));
        var keep = allowed?.ToHashSet();
        var names = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var row in rows.Where(r => (keep is null || keep.Contains(r.Id)) && (group is null || group.Contains(r.Id))))
            names[names.ContainsKey(row.Name) ? $"{row.Name} ({row.Id})" : row.Name] = row.Id;
        return names;
    }
}
