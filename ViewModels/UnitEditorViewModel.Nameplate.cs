using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>
/// One value read from the nameplate, with its Use tick (B3.32): what it fills (the listed option it matches), and why it can't be used or
/// starts unticked (it would replace a value the unit has).
/// </summary>
public sealed partial class NameplateFindingRow(NameplateFinding finding, string? target, string? warning, bool canUse, bool startUsed) : ObservableObject
{
    public NameplateFinding Finding { get; } = finding;

    /// <summary>Ticked: Use These fills its field.</summary>
    [ObservableProperty] private bool _isUsed = canUse && startUsed;

    public string Label => Finding.Label;
    public string Value => Finding.Value;

    /// <summary>What the field gets: the reference model's own spelling for a manufacturer or model ("GE Healthcare" for "GE").</summary>
    public string? Target { get; } = target;

    /// <summary>"Fills GE Healthcare" when that differs from what was read.</summary>
    public string? FillText => Target is { } t && !string.Equals(t, Finding.Value, StringComparison.Ordinal) ? $"Fills {t}" : null;

    public bool HasFillText => FillText is not null;
    public string SourceText => Finding.Source == NameplateReader.RulesSource ? Finding.Snippet : "Read by Claude";
    public string? Warning { get; } = warning ?? finding.Note;
    public bool HasWarning => Warning is not null;

    /// <summary>False for a manufacturer or model that is not among the reference models (the editor lists those only).</summary>
    public bool CanUse { get; } = canUse;
}

/// <summary>
/// Read Nameplate… in the unit editor (B3.32, b2 #18): a photo of the nameplate, or a PDF of it, gives the manufacturer, model, model
/// number, serial number and date of manufacture for review; Use These fills the ticked ones, and the unit is still saved by hand. A PDF's
/// text is read by rules. A photo is read by the Claude assistant when this computer has a key; without one, Olympus says so and the fields
/// are typed (there is no OCR in Olympus).
/// </summary>
public partial class UnitEditorViewModel
{
    public ObservableCollection<NameplateFindingRow> NameplateFindings { get; } = [];

    public bool HasNameplateFindings => NameplateFindings.Count > 0;

    /// <summary>What the reading found, or why nothing was read; empty before a file is chosen.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNameplateMessage))]
    private string _nameplateMessage = string.Empty;

    public bool HasNameplateMessage => NameplateMessage.Length > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanReadNameplateWithClaude))]
    private bool _isReadingNameplate;

    private string? _nameplateText;

    /// <summary>The tooltip of Read Nameplate…: what it reads on this computer.</summary>
    public string NameplateTip => ClaudeClient.HasKey
        ? "Choose a photo or PDF of the unit's nameplate. Claude reads a photo; a PDF's text is read on this computer. You check each value before it is used."
        : "Choose a PDF of the unit's nameplate to read its typed text. Photos need the Claude assistant (Administration › Security › Claude API).";

    /// <summary>Read with Claude shows after a PDF was read by rules, with a key on this computer.</summary>
    public bool CanReadNameplateWithClaude => _nameplateText is { Length: > 0 } && ClaudeClient.HasKey && !IsReadingNameplate;

    [RelayCommand]
    private async Task ReadNameplate(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a photo or PDF of the nameplate",
            FileTypeFilter = AttachableFileTypes.PickerFilter("Nameplate photo or PDF", AttachableFileTypes.Images.Append("pdf"))
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) await ReadNameplateFileAsync(path);
    }

    /// <summary>Reads a nameplate file (picker, tests): a PDF by rules, a photo by Claude when there is a key.</summary>
    internal async Task ReadNameplateFileAsync(string path)
    {
        NameplateFindings.Clear();
        _nameplateRead.Clear();
        _nameplateText = null;
        OnPropertyChanged(nameof(HasNameplateFindings));
        OnPropertyChanged(nameof(CanReadNameplateWithClaude));
        var name = Path.GetFileName(path);
        var isPdf = string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
        if (!isPdf && !ClaudeClient.HasKey)
        {
            NameplateMessage = "Olympus can't read text in a photo on its own. Type the fields from the photo, or choose a PDF with typed text. " +
                               "With a Claude API key (Administration › Security) Olympus reads nameplate photos too.";
            return;
        }

        IsReadingNameplate = true;
        try
        {
            List<NameplateFinding> found = [];
            string? text = null;
            var failure = await AttemptAsync(async () =>
            {
                var data = await Task.Run(() => File.ReadAllBytes(path));
                if (isPdf)
                {
                    text = string.Join("\n", await Task.Run(() => PdfText.PageTexts(data, 4, out _)));
                    found = NameplateReader.Read(text, CultureInfo.CurrentCulture).ToList();
                }
                else found = await NameplateAssistant.ReadPhotoAsync(data, name);
            }, isPdf ? "Could not read the PDF's text." : "Claude could not read the photo. Type the fields from the photo.");
            if (failure is not null)
            {
                NameplateMessage = failure;
                return;
            }

            if (isPdf && string.IsNullOrWhiteSpace(text))
            {
                NameplateMessage = "This PDF has no text to read (a scan). Type the fields" + (ClaudeClient.HasKey ? ", or choose a photo for Claude to read." : ".");
                return;
            }

            _nameplateText = text;
            OnPropertyChanged(nameof(CanReadNameplateWithClaude));
            ShowNameplate(found);
        }
        finally
        {
            IsReadingNameplate = false;
        }
    }

    private readonly List<NameplateFinding> _nameplateRead = [];

    /// <summary>Lists the findings for review (tests call it with findings of their own); a later reading joins the earlier one.</summary>
    internal void ShowNameplate(IEnumerable<NameplateFinding> findings)
    {
        foreach (var finding in findings)
            if (!_nameplateRead.Any(f => f.Field == finding.Field && string.Equals(f.Value, finding.Value, StringComparison.OrdinalIgnoreCase)))
                _nameplateRead.Add(finding);

        // every row is checked against the whole reading: a model is looked up under the manufacturer read with it, whatever the order
        NameplateFindings.Clear();
        foreach (var finding in _nameplateRead)
        {
            var (target, warning, canUse) = NameplateCheck(finding);
            var first = NameplateFindings.All(r => r.Finding.Field != finding.Field);   // a second reading of a field starts unticked
            NameplateFindings.Add(new NameplateFindingRow(finding, target, warning, canUse, first && warning is null));
        }

        OnPropertyChanged(nameof(HasNameplateFindings));
        NameplateMessage = NameplateFindings.Count == 0
            ? "Nothing on the nameplate was recognised. Type the fields" + (CanReadNameplateWithClaude ? " or try Read with Claude." : ".")
            : $"Found {NameplateFindings.Count.Plural("value")}. Check each against the nameplate, tick the ones to use, then Use These.";
    }

    /// <summary>The manufacturer the reading names (its listed spelling), else the form's.</summary>
    private string? NameplateMake() =>
        _nameplateRead.Where(f => f.Field == NameplateField.Make).Select(f => ClosestOption(MakeOptions, f.Value)).FirstOrDefault(m => m is not null) ?? Make;

    /// <summary>
    /// What a value fills, why it can't be used (a make or model the reference models do not list), or why it starts unticked (it replaces
    /// a value the unit has).
    /// </summary>
    private (string? Target, string? Warning, bool CanUse) NameplateCheck(NameplateFinding finding)
    {
        string? Replaces(string? current, string target) =>
            !string.IsNullOrWhiteSpace(current) && !string.Equals(current.Trim(), target, StringComparison.OrdinalIgnoreCase)
                ? $"Replaces {current.Trim()}. Is it the right nameplate?"
                : null;

        switch (finding.Field)
        {
            case NameplateField.Make:
                if (Modality is null) return (null, "Choose the modality first: the manufacturer list follows it.", false);
                return ClosestOption(MakeOptions, finding.Value) is { } make
                    ? (make, Replaces(Make, make), true)
                    : (null, $"{finding.Value} is not among the {Modality} reference models. Add it on the Resources page, or pick a listed manufacturer.", false);
            case NameplateField.Model:
            {
                var maker = NameplateMake();
                var models = ModelsFor(Modality).Where(m => SameText(m.Make, maker)).Select(m => m.Model!.Trim());
                return ClosestOption(models, finding.Value) is { } model
                    ? (model, Replaces(Model, model), true)
                    : (null, $"{finding.Value} is not among {maker ?? "this manufacturer"}'s reference models.", false);
            }
            case NameplateField.ModelNumber:
                return (finding.Value, Replaces(ModelNumber, finding.Value), true);
            case NameplateField.SerialNumber:
                return (finding.Value, Replaces(SerialNumber, finding.Value), true);
            default:
                var day = DateTime.TryParseExact(finding.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
                var shown = day?.ToString("d", CultureInfo.CurrentCulture) ?? finding.Value;
                return (shown, ManufactureDate is { } had && day is { } now && had.Date != now.Date
                    ? $"Replaces {had.ToString("d", CultureInfo.CurrentCulture)}. Is it the right nameplate?" : null, day is not null);
        }
    }

    /// <summary>
    /// The option that is <paramref name="value"/>, or the longest one that holds it (or that it holds) as whole words ("GE Healthcare" for
    /// "GE", not "Siemens"); null when none.
    /// </summary>
    private static string? ClosestOption(IEnumerable<string> options, string value)
    {
        var list = options.ToList();
        return list.FirstOrDefault(o => SameText(o, value)) ??
               list.Where(o => o.Trim().Length >= 2 && (HasWords(o, value) || HasWords(value, o))).OrderByDescending(o => o.Length).FirstOrDefault();
    }

    private static bool HasWords(string text, string words) =>
        words.Trim().Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(text,
            @"(?<![\p{L}\p{N}])" + System.Text.RegularExpressions.Regex.Escape(words.Trim()) + @"(?![\p{L}\p{N}])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Asks the Claude assistant to read the PDF's text too; its values join the list.</summary>
    [RelayCommand]
    private async Task ReadNameplateWithClaude()
    {
        if (!CanReadNameplateWithClaude || _nameplateText is not { } text) return;
        IsReadingNameplate = true;
        try
        {
            List<NameplateFinding> read = [];
            if (await AttemptAsync(async () => read = await NameplateAssistant.ReadTextAsync(text), "Claude could not read the nameplate. The rules' values are still here.") is { } failure)
            {
                NameplateMessage = failure;
                return;
            }

            ShowNameplate(read);
        }
        finally
        {
            IsReadingNameplate = false;
        }
    }

    /// <summary>Fills the ticked values into the form; nothing is saved until Save.</summary>
    [RelayCommand]
    private void UseNameplate()
    {
        var ticked = NameplateFindings.Where(r => r.IsUsed && r.CanUse).ToList();
        if (ticked.GroupBy(r => r.Finding.Field).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            NameplateMessage = $"Tick one {twice.First().Label.ToLowerInvariant()} only: {twice.Count()} are ticked.";
            return;
        }

        var used = 0;
        // the manufacturer first: it lists the models
        foreach (var row in ticked.OrderBy(r => r.Finding.Field))
        {
            var v = row.Finding.Value;
            switch (row.Finding.Field)
            {
                case NameplateField.Make when row.Target is { } make: Make = make; break;
                case NameplateField.Model when row.Target is { } model && ModelOptions.Contains(model, StringComparer.OrdinalIgnoreCase): Model = model; break;
                case NameplateField.Model: continue;
                case NameplateField.ModelNumber: ModelNumber = v; break;
                case NameplateField.SerialNumber: SerialNumber = v; break;
                case NameplateField.ManufactureDate when DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d):
                    ManufactureDate = d;
                    break;
                default: continue;
            }

            used++;
        }

        NameplateMessage = used == 0 ? "Tick the values to use first." : $"{used.Plural("value")} filled in. Check the form, then Save.";
    }
}
