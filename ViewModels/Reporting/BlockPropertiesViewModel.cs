using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The properties pane of the report designer. It follows the selected block of the open template draft (an <see cref="ILayoutHost"/>) and
/// shows ONE generic form built from the block catalogue: a field for each property of the block, its <c>when</c> condition and the Internal tick.
/// With nothing selected it shows the page and style settings. Every change goes through <see cref="LayoutEditor"/> and then <see cref="ILayoutHost.Apply"/>;
/// a refused change puts its reason in <see cref="Message"/> and the form shows the stored value again. It holds no Avalonia type.
/// </summary>
public sealed class BlockPropertiesViewModel : ViewModelBase, IDisposable
{
    /// <summary>The title when no block is selected.</summary>
    public const string PageAndStyleTitle = "Page and style";

    /// <summary>The message when a picture file cannot be added.</summary>
    public const string PictureRejectedMessage = "That picture could not be added. Choose a PNG, JPEG, BMP or WebP file under 20 MB.";

    /// <summary>The message when the template version is read-only.</summary>
    public const string ReadOnlyMessage = "This template version can't be edited.";

    // The page and style settings table is the shared one in PropertyRules, so the form, the editor and the validator use the same limits.
    private static readonly IReadOnlyList<(PropertyDescription Description, PropertyScope Scope)> PageAndStyle =
        PropertyRules.PageSettings.Select(p => (p, PropertyScope.Page))
            .Concat(PropertyRules.StyleSettings.Select(p => (p, PropertyScope.Style)))
            .ToList();

    private readonly ILayoutHost _host;
    private readonly ContentImageStore? _suppliedStore;
    private ContentImageStore? _imageStore;
    private string _identity = string.Empty;
    private string? _blockId;
    private string _title = PageAndStyleTitle;
    private bool _hasBlock;
    private string _message = string.Empty;
    private string _when = string.Empty;
    private string _whenProblem = string.Empty;
    private bool _internal;
    private bool _loadingMeta;
    private ReportLayout? _shownLayout;
    private string? _shownBlockId;

    /// <summary>Creates the pane's view model for an open template draft and shows the selected block (or the page and style settings).</summary>
    /// <param name="host">The open draft.</param>
    /// <param name="imageStore">Where template pictures are stored; null means the store for <c>ReportTemplates/images</c>.</param>
    public BlockPropertiesViewModel(ILayoutHost host, ContentImageStore? imageStore = null)
    {
        _host = host;
        _suppliedStore = imageStore;
        _host.PropertyChanged += OnHostChanged;
        Reload(force: true);
    }

    /// <summary>The fields of the form: one per catalogue property of the selected block, or the page and style settings.</summary>
    public ObservableCollection<PropertyFieldViewModel> Fields { get; } = new();

    /// <summary>The label of the selected block's type, or "Page and style" when nothing is selected.</summary>
    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    /// <summary>True when a block is selected (the condition and the Internal tick then show).</summary>
    public bool HasBlock
    {
        get => _hasBlock;
        private set => SetProperty(ref _hasBlock, value);
    }

    /// <summary>True when the draft can be edited; the form is read-only otherwise.</summary>
    public bool CanEdit => _host.CanEdit;

    /// <summary>The reason the last change was refused; empty when there is none.</summary>
    public string Message
    {
        get => _message;
        private set
        {
            if (!SetProperty(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
            if (value.Length == 0) SetMessageField(null);
            OnPropertyChanged(nameof(ShowsMessageAtTop));
        }
    }

    /// <summary>True when <see cref="Message"/> has text.</summary>
    public bool HasMessage => _message.Length > 0;

    private PropertyFieldViewModel? _messageField;

    /// <summary>
    /// True when the message belongs to no one field (a read-only version, a refusal from the canvas), so the pane shows it above the
    /// form. A value refused in a field shows under that field instead (RPT-08, <see cref="PropertyFieldViewModel.Error"/>).
    /// </summary>
    public bool ShowsMessageAtTop => HasMessage && _messageField is null;

    /// <summary>The field the message is about (it shows under that field); null for a message about none.</summary>
    internal PropertyFieldViewModel? MessageField => _messageField;

    private void SetMessageField(PropertyFieldViewModel? field)
    {
        if (_messageField is not null && !ReferenceEquals(_messageField, field)) _messageField.Error = string.Empty;
        _messageField = field is not null && Fields.Contains(field) ? field : null;
        if (_messageField is not null) _messageField.Error = Message;
        OnPropertyChanged(nameof(ShowsMessageAtTop));
    }

    /// <summary>The block's condition on the test session (a formula over <c>{session.…}</c> variables); empty means always. Changing it edits the block.</summary>
    public string When
    {
        get => _when;
        set
        {
            var v = value ?? string.Empty;
            if (_when == v) return;
            _when = v;
            OnPropertyChanged();
            UpdateWhenProblem();
            if (_loadingMeta || _blockId is not { } id) return;
            if (!Commit(layout => LayoutEditor.SetWhen(layout, id, v))) Reload();
        }
    }

    /// <summary>What is wrong with the condition (the first problem the formula check finds); empty when it is valid or empty.</summary>
    public string WhenProblem
    {
        get => _whenProblem;
        private set
        {
            if (SetProperty(ref _whenProblem, value)) OnPropertyChanged(nameof(HasWhenProblem));
        }
    }

    /// <summary>True when <see cref="WhenProblem"/> has text.</summary>
    public bool HasWhenProblem => _whenProblem.Length > 0;

    /// <summary>The label of the Internal tick.</summary>
    public string InternalLabel => "Internal (left out of the client copy)";

    /// <summary>True when the block carries the internal tag (it is left out of a client copy). Changing it edits the block.</summary>
    public bool Internal
    {
        get => _internal;
        set
        {
            if (_internal == value) return;
            _internal = value;
            OnPropertyChanged();
            if (_loadingMeta || _blockId is not { } id) return;
            if (!Commit(layout => LayoutEditor.SetInternal(layout, id, value))) Reload();
        }
    }

    /// <summary>Set by the view: opens a file picker and returns the path of the chosen picture file, or null when none was chosen.</summary>
    public Func<Task<string?>>? PickImageFile { get; set; }

    internal ILayoutHost Host => _host;

    /// <summary>How many times the form was reloaded from the draft (a test seam: one edit must cost one reload).</summary>
    internal int ReloadCount { get; private set; }

    internal ContentImageStore ImageStore => _imageStore ??= _suppliedStore ?? new ContentImageStore("ReportTemplates/images");

    /// <summary>Stops following the draft.</summary>
    public void Dispose() => _host.PropertyChanged -= OnHostChanged;

    // ------------------------------------------------------------------ following the draft

    private void OnHostChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Only what the form shows matters; the draft also raises IsDirty, CanUndo, HasErrors, EditProblem and so on for one edit (A21-01).
        switch (e.PropertyName)
        {
            case nameof(ILayoutHost.CanEdit):
                OnPropertyChanged(nameof(CanEdit));
                break;
            case nameof(ILayoutHost.TestChoices) or nameof(ILayoutHost.SectionChoices):
                Reload(force: true);
                break;
            case nameof(ILayoutHost.Layout) or nameof(ILayoutHost.SelectedBlockId):
                // One edit raises SelectedBlockId and Layout; the second finds the same layout and selection already shown.
                if (!ReferenceEquals(_shownLayout, _host.Layout) || _shownBlockId != _host.SelectedBlockId) Reload(force: false);
                break;
        }
    }

    internal void Reload() => Reload(force: false);

    private void Reload(bool force)
    {
        ReloadCount++;
        var layout = _host.Layout;
        _shownLayout = layout;
        _shownBlockId = _host.SelectedBlockId;
        var block = _host.SelectedBlockId is { } id ? FindBlock(layout, id) : null;
        var identity = block is null ? "page" : block.Type + ":" + block.Id;
        var source = block ?? PageSource(layout);

        if (force || identity != _identity)
        {
            _identity = identity;
            Message = string.Empty;
            SetMessageField(null);
            Fields.Clear();
            IReadOnlyList<(PropertyDescription Description, PropertyScope Scope)> specs = block is null
                ? PageAndStyle
                : (BlockCatalogue.Find(block.Type)?.Properties ?? Array.Empty<PropertyDescription>())
                    .Where(p => !BlockCatalogue.IsHidden(p))
                    .Select(p => (p, PropertyScope.Block)).ToList();
            // RPT-08: the fields under small headings, Content (or Page) first, then Style; the catalogue's order inside each group.
            var fields = specs.Select(s => new PropertyFieldViewModel(this, s.Description, s.Scope))
                .OrderBy(f => f.Group == "Style" ? 1 : 0)
                .ToList();
            string? group = null;
            foreach (var field in fields)
            {
                field.ShowsGroupHeading = field.Group != group;
                group = field.Group;
                field.Refresh(source);
                Fields.Add(field);
            }
        }
        else
        {
            foreach (var field in Fields) field.Refresh(source);
        }

        _blockId = block?.Id;
        HasBlock = block is not null;
        Title = block is null ? PageAndStyleTitle : BlockCatalogue.Find(block.Type)?.Label ?? block.Type;

        _loadingMeta = true;
        try
        {
            var when = block?.When ?? string.Empty;
            if (_when != when)
            {
                _when = when;
                OnPropertyChanged(nameof(When));
                UpdateWhenProblem();
            }

            var isInternal = block?.HasTag("internal") == true;
            if (_internal != isInternal)
            {
                _internal = isInternal;
                OnPropertyChanged(nameof(Internal));
            }
        }
        finally
        {
            _loadingMeta = false;
        }
    }

    private void UpdateWhenProblem()
    {
        if (string.IsNullOrWhiteSpace(_when))
        {
            WhenProblem = string.Empty;
            return;
        }

        var check = FormulaValidator.ValidateBlockWhen(_when);
        WhenProblem = check.Errors.Count > 0 ? check.Errors[0].Message : string.Empty;
    }

    private static ReportBlock? FindBlock(ReportLayout layout, string id) =>
        FindBlock(layout.Header, id) ?? FindBlock(layout.Body, id) ?? FindBlock(layout.Footer, id);

    private static ReportBlock? FindBlock(IEnumerable<ReportBlock> blocks, string id)
    {
        foreach (var block in blocks)
        {
            if (block.Id == id) return block;
            if (block.Children is null) continue;
            foreach (var column in block.Children)
                if (FindBlock(column, id) is { } found) return found;
        }
        return null;
    }

    /// <summary>The page and style settings as the properties of a block, so a field reads them the same way as a block property.</summary>
    private static ReportBlock PageSource(ReportLayout layout) => new()
    {
        Id = "page",
        Props = new JsonObject
        {
            ["size"] = JsonValue.Create(layout.Page.Size),
            ["orientation"] = JsonValue.Create(layout.Page.Orientation),
            ["margins"] = JsonValue.Create(layout.Page.Margins),
            ["font"] = JsonValue.Create(layout.Page.Font),
            ["baseSize"] = JsonValue.Create(layout.Page.BaseSize),
            ["draftWatermark"] = JsonValue.Create(layout.Page.DraftWatermark),
            ["internalWatermark"] = JsonValue.Create(layout.Page.InternalWatermark),
            ["bookmarks"] = JsonValue.Create(layout.Page.Bookmarks),
            ["archivePdf"] = JsonValue.Create(layout.Page.ArchivePdf),
            ["accent"] = JsonValue.Create(layout.Styles.Accent),
            ["tableStripe"] = JsonValue.Create(layout.Styles.TableStripe),
            ["nearLimitPercent"] = JsonValue.Create(layout.Styles.NearLimitPercent)
        }
    };

    // ------------------------------------------------------------------ editing

    /// <summary>Applies one field's new value through the layout editor; a refused change is reported and the field is read back.</summary>
    internal bool CommitField(PropertyFieldViewModel field, JsonNode? value)
    {
        var blockId = _blockId;
        var ok = field.Scope switch
        {
            PropertyScope.Block => blockId is not null && Commit(layout => LayoutEditor.SetProp(layout, blockId, field.Name, value)),
            PropertyScope.Page => Commit(layout => LayoutEditor.SetPage(layout, field.Name, value)),
            _ => Commit(layout => LayoutEditor.SetStyle(layout, field.Name, value))
        };
        if (!ok)
        {
            Reload();
            if (HasMessage) SetMessageField(field);
        }
        return ok;
    }

    private bool Commit(Func<ReportLayout, LayoutEdit> edit)
    {
        if (!_host.CanEdit)
        {
            Message = ReadOnlyMessage;
            return false;
        }

        var result = edit(_host.Layout);
        if (!result.Ok)
        {
            Message = result.Problem ?? string.Empty;
            return false;
        }

        if (!_host.Apply(result))
        {
            Message = "That change was not applied.";
            return false;
        }

        // The host's Layout notification reloads the form once; no explicit reload here.
        Message = string.Empty;
        return true;
    }

    /// <summary>Shows a reason a change was refused.</summary>
    internal void Report(string message)
    {
        Message = message;
        SetMessageField(null);
    }

    /// <summary>Shows a reason a value typed into <paramref name="field"/> was refused, under that field.</summary>
    internal void Report(string message, PropertyFieldViewModel field)
    {
        Message = message;
        SetMessageField(field);
    }

    /// <summary>Reads a picture file; null when it is missing, too large or cannot be read.</summary>
    internal async Task<byte[]?> ReadPictureFileAsync(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > ContentImageStore.MaxSourceBytes) return null;
            return await File.ReadAllBytesAsync(path);
        }
        catch (IOException e)
        {
            return PictureUnreadable(e);
        }
        catch (UnauthorizedAccessException e)
        {
            return PictureUnreadable(e);
        }
        catch (ArgumentException e)
        {
            return PictureUnreadable(e);
        }
        catch (NotSupportedException e)
        {
            return PictureUnreadable(e);
        }
    }

    private static byte[]? PictureUnreadable(System.Exception error)
    {
        LogService.Error("Could not read a picture file for a report template", error);
        return null;
    }
}
