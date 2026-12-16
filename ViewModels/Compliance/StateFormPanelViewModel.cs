using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>One field of a form with the Olympus value it takes ("(leave empty)" when none).</summary>
public sealed partial class FormFieldRow : ObservableObject
{
    public FormFieldRow(FormFieldInfo info, IReadOnlyList<FormDataKey> keys, FormDataKey chosen)
    {
        (Info, Keys, _key) = (info, keys, chosen);
    }

    public FormFieldInfo Info { get; }

    public string Name => Info.Name;

    public string KindText => Info.IsFillable ? Info.Kind : Info.Kind + " (not filled)";

    public IReadOnlyList<FormDataKey> Keys { get; }

    [ObservableProperty] private FormDataKey _key;
}

/// <summary>
/// The state form mapper and filler (Q50). An administrator opens a state's fillable PDF, sees its fields and chooses what each takes (the site, the unit, the test, who signed it, a result);
/// the map is saved with the form. Anyone on the staff then chooses a map and a test, sees what each field will hold (and that the test is not signed, when it is not) and saves the filled
/// PDF. The form is never sent. A PDF with no fillable fields says so.
/// </summary>
public sealed partial class StateFormPanelViewModel : ObservableObject
{
    public const string None = "(leave empty)";
    private static readonly FormDataKey Empty = new("", None);

    private readonly Action _changed;
    private byte[]? _pdf;
    private Dictionary<string, int> _sites = [];
    private List<TestSession> _sessions = [];
    private IReadOnlyList<FormDataKey> _keys = StateFormData.Fixed;

    public StateFormPanelViewModel(Action changed) => _changed = changed;

    public bool IsAdministrator => GlobalConfig.currentUser is { IsAdministrator: true };

    [ObservableProperty] private string? _message;

    // ---- the map (administrators)

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasForm))] private string? _formName;

    public bool HasForm => FormName is not null;

    [ObservableProperty] private string _mapName = "";

    [ObservableProperty] private string _mapState = "";

    public ObservableCollection<FormFieldRow> FieldRows { get; } = [];

    public void LoadForm(string fileName, byte[] pdf)
    {
        Message = null;
        FieldRows.Clear();
        FormName = null;
        try
        {
            var fields = StateFormFiller.Fields(pdf);
            _pdf = pdf;
            FormName = fileName;
            MapName = Path.GetFileNameWithoutExtension(fileName);
            var keys = new List<FormDataKey> { Empty };
            keys.AddRange(StateFormData.Fixed);
            foreach (var field in fields) FieldRows.Add(new FormFieldRow(field, keys, Empty));
        }
        catch (InvalidDataException ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private async Task OpenForm(Control? anchor)
    {
        if (!IsAdministrator) { Message = "Only an administrator maps a form."; return; }
        var top = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                  ?? (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (top is null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a state form (PDF)", AllowMultiple = false, FileTypeFilter = [ExportService.PdfFile] });
        if (files.FirstOrDefault() is not { } file) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            if (stream.CanSeek && stream.Length > StateFormFiller.MaxBytes) { Message = "The file is over 25 MB."; return; }
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            LoadForm(file.Name, memory.ToArray());
        }
        catch (IOException ex) { Message = "Could not read the file: " + ex.Message; }
    }

    [RelayCommand]
    private void SaveMap()
    {
        if (_pdf is null || FormName is null) return;
        try
        {
            var hash = Convert.ToHexString(SHA256.HashData(_pdf)).ToLowerInvariant();
            var stored = $"{hash[..12]}-{GlobalConfig.SafeFileName(FormName, "form.pdf")}";
            var folder = Path.Combine(GlobalConfig.assetsRoot, "StateForms");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, stored), _pdf);
            var map = FieldRows.Where(r => r.Key.Key.Length > 0).ToDictionary(r => r.Name, r => r.Key.Key);
            StateFormMaps.Save(0, MapName, MapState, stored, hash, map, null);
            Message = $"Saved the map of {map.Count} field{(map.Count == 1 ? "" : "s")}.";
            FormName = null;
            FieldRows.Clear();
            _pdf = null;
            _changed();
        }
        catch (UnauthorizedAccessException ex) { Message = ex.Message; }
        catch (ArgumentException ex) { Message = ex.Message; }
        catch (IOException ex) { Message = "Could not keep the form: " + ex.Message; }
    }

    // ---- the fill (staff)

    public ObservableCollection<StateFormMap> Maps { get; } = [];

    public IReadOnlyList<string> SiteChoices { get; private set; } = [];

    public ObservableCollection<string> TestChoices { get; } = [];

    public bool HasMaps => Maps.Count > 0;

    public bool HasTests => TestChoices.Count > 0;

    [ObservableProperty] private StateFormMap? _map;

    [ObservableProperty] private string? _site;

    [ObservableProperty] private string? _test;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNotice))] private string? _notice;

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    public ObservableCollection<string> Preview { get; } = [];

    public void SetSites(Dictionary<string, int> sites)
    {
        _sites = sites;
        SiteChoices = sites.Keys.ToList();
        OnPropertyChanged(nameof(SiteChoices));
        Maps.Clear();
        foreach (var map in StateFormMaps.All().Where(m => !m.IsEmpty)) Maps.Add(map);
        OnPropertyChanged(nameof(HasMaps));
    }

    partial void OnSiteChanged(string? value)
    {
        TestChoices.Clear();
        _sessions = value is not null && _sites.TryGetValue(value, out var id) ? TestManager.GetSessionsForSite(id).Take(40).ToList() : [];
        foreach (var s in _sessions) TestChoices.Add(Label(s));
        OnPropertyChanged(nameof(HasTests));
        Test = null;
        ShowPreview();
    }

    private static string Label(TestSession s) => $"{s.TestDate:yyyy-MM-dd}, {s.TestType}, {(s.IsSigned ? "signed" : "not signed")} (#{s.Id})";

    partial void OnTestChanged(string? value) => ShowPreview();

    partial void OnMapChanged(StateFormMap? value) => ShowPreview();

    private (TestSession? Session, StateFormData? Data) Read()
    {
        if (Test is null || _sessions.FirstOrDefault(s => Label(s) == Test) is not { Id: { } id }) return (null, null);
        var session = TestManager.GetSession(id);
        if (session is null) return (null, null);
        var unit = EquipmentManager.GetUnit(session.UnitId);
        var site = Site;
        return (session, StateFormData.From(session, site, unit));
    }

    private void ShowPreview()
    {
        Preview.Clear();
        Notice = null;
        var (_, data) = Read();
        if (Map is null || data is null) return;
        Notice = data.Notice;
        foreach (var (field, key) in Map.Fields)
            Preview.Add($"{field} = {(data.Values.TryGetValue(key, out var value) && value.Length > 0 ? value : "(nothing for " + key + ")")}");
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAsking))] private string? _question;

    public bool IsAsking => Question is not null;

    private Control? _anchor;

    [RelayCommand]
    private async Task SaveFilled(Control? anchor)
    {
        Message = null;
        _anchor = anchor;
        var (_, data) = Read();
        if (Map is null || data is null) { Message = "Choose the form and the test first."; return; }
        // A form made from a test that is not signed is a draft: ask first, and the file name says so.
        if (data.Notice is not null) { Question = "This test is not signed. Fill the form as a draft? The file name will say DRAFT-not-signed, and the form must not be filed until the test is signed."; return; }
        await Fill(anchor, draft: false);
    }

    [RelayCommand]
    private async Task Yes()
    {
        Question = null;
        await Fill(_anchor, draft: true);
    }

    [RelayCommand]
    private void No() => Question = null;

    private async Task Fill(Control? anchor, bool draft)
    {
        var (_, data) = Read();
        if (Map is null || data is null) return;
        try
        {
            var path = Path.Combine(GlobalConfig.assetsRoot, "StateForms", Path.GetFileName(Map.FormFile ?? ""));
            if (!File.Exists(path)) { Message = "The form file is not on this computer yet. Sync, or ask an administrator to open and save the map again."; return; }
            if (new FileInfo(path).Length > StateFormFiller.MaxBytes) { Message = "The form file is over 25 MB."; return; }
            var bytes = await File.ReadAllBytesAsync(path);
            // The map was made for one file; a file that has changed since is not the form it describes.
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), Map.FormHash, StringComparison.OrdinalIgnoreCase))
            {
                Message = "The form file is not the one this map was made for. Ask an administrator to open the form and save the map again.";
                return;
            }

            var values = Map.Fields.Where(f => data.Values.TryGetValue(f.Value, out var v) && v.Length > 0).ToDictionary(f => f.Key, f => data.Values[f.Value]);
            var result = StateFormFiller.Fill(bytes, values);
            var name = $"{GlobalConfig.SafeFileName(Map.Name, "form")}_{DateTime.Today:yyyy-MM-dd}{(draft ? "_DRAFT-not-signed" : "")}.pdf";
            var saved = await ExportService.SaveAsync(anchor, "Save the filled form", name, ExportService.PdfFile, () => Task.FromResult(result.Pdf));
            if (saved is not null)
                Message = "Saved. Check it, then send it yourself; Olympus sends nothing." + (result.Left.Count > 0 ? " Left as they were: " + string.Join("; ", result.Left) + "." : "")
                          + (result.Removed.Count > 0 ? " Not copied into the filled form: " + string.Join(", ", result.Removed) + "." : "");
        }
        catch (InvalidDataException ex) { Message = ex.Message; }
        catch (IOException ex) { Message = "Could not save the form: " + ex.Message; }
    }
}
