using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>One proposed test on the Draft From Standard panel: Accept or Skip (B4.15).</summary>
public sealed partial class StandardDraftRow : ObservableObject
{
    public StandardDraftRow(StandardDraftTest test) { Test = test; _accept = true; }

    public StandardDraftTest Test { get; }
    [ObservableProperty] private bool _accept;
    public string Title => Test.Name;
    public string Section => Test.Section;
    public string LimitText => Test.LimitText;
    public string Source => (Test.Page is { } p ? $"Page {p}" : "No page") + " · " + (Test.IsAiMade ? "AI-made (Claude): check it" : "Rules");
    public string Evidence => string.IsNullOrWhiteSpace(Test.Evidence) ? "" : "Read from: " + Test.Evidence;
    public string Requirement => Test.Requirement;
    public string? Note => Test.Note;
    public bool HasNote => !string.IsNullOrEmpty(Test.Note);
    public string AccessibleName => $"{Title}, {LimitText}, {Source}";
}

/// <summary>
/// Draft Suite From Standard (B4.15), on the Coverage tab: an administrator picks a standards PDF, the tests read from it are listed with page,
/// limit and the words they came from (Claude when a key is set, else the rules), and the accepted ones are added to the draft of the chosen
/// modality's suite. Nothing is published and nothing is added without Accept.
/// </summary>
public sealed partial class StandardDraftViewModel : ViewModelBase
{
    private readonly Func<SuiteDraftViewModel?> _openDraft;

    public StandardDraftViewModel(Func<SuiteDraftViewModel?> openDraft)
    {
        _openDraft = openDraft;
        _modality = Modalities.CT;
    }

    public IReadOnlyList<string> ModalityChoices => Modalities.All;
    public ObservableCollection<StandardDraftRow> Rows { get; } = [];

    [ObservableProperty] private string _modality;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPanel))] private string _title = string.Empty;
    [ObservableProperty] private string? _note;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] private string? _message;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPanel))] private bool _isReading;

    public bool HasMessage => !string.IsNullOrEmpty(Message);
    public bool HasNote => !string.IsNullOrEmpty(Note);
    public bool HasPanel => IsReading || Rows.Count > 0 || !string.IsNullOrEmpty(Title);
    public int AcceptedCount => Rows.Count(r => r.Accept);
    public string AcceptText => $"Add {AcceptedCount} To {Modality} Draft";

    /// <summary>Opens the file picker over the control; tests set this.</summary>
    internal Func<Control?, Task<string?>> PickPdf { get; set; } =
        owner => owner is null ? Task.FromResult<string?>(null) : Views.PageViewHelpers.OpenFileAsync(owner, "Choose a standard (PDF)", ExportService.PdfFile);

    [RelayCommand]
    private async Task Choose(Control? anchor)
    {
        var path = await PickPdf(anchor);
        if (string.IsNullOrWhiteSpace(path)) return;
        await ReadFileAsync(path);
    }

    /// <summary>Reads the PDF at <paramref name="path"/> and lists the proposals.</summary>
    public async Task ReadFileAsync(string path)
    {
        Message = null;
        ProviderReportText? text = null;
        var error = await AttemptAsync(async () =>
        {
            ClientAccess.EnsureAdministrator("Only an administrator can draft a suite from a standard.");
            var bytes = await File.ReadAllBytesAsync(path);
            text = ProviderReportFile.Read(bytes);
        }, "The PDF could not be read.");
        if (error is not null || text is null) { Message = error; return; }
        IsReading = true;
        try
        {
            List<StandardDraftTest> tests = [];
            string? note = null;
            var failed = await AttemptAsync(async () => { (tests, note) = await StandardDraftReader.ReadAsync(text.Pages); }, "The standard could not be read.");
            if (failed is not null) { Message = failed; return; }
            Rows.Clear();
            foreach (var t in tests)
            {
                var row = new StandardDraftRow(t);
                row.PropertyChanged += (_, _) => { OnPropertyChanged(nameof(AcceptedCount)); OnPropertyChanged(nameof(AcceptText)); };
                Rows.Add(row);
            }
            Title = Path.GetFileNameWithoutExtension(path);
            Note = string.Join(" ", new[] { note, text.LimitNotice }.Where(s => !string.IsNullOrEmpty(s)));
            OnPropertyChanged(nameof(HasNote));
            Message = tests.Count == 0 ? "No tests could be read from this PDF. Check that it has tables or tolerance lines as text." : null;
            OnPropertyChanged(nameof(AcceptedCount));
            OnPropertyChanged(nameof(AcceptText));
        }
        finally
        {
            IsReading = false;
            OnPropertyChanged(nameof(HasPanel));
        }
    }

    partial void OnModalityChanged(string value) => OnPropertyChanged(nameof(AcceptText));

    [RelayCommand]
    private void AcceptAll() { foreach (var r in Rows) r.Accept = true; }

    [RelayCommand]
    private void SkipAll() { foreach (var r in Rows) r.Accept = false; }

    [RelayCommand]
    private void Close()
    {
        Rows.Clear();
        Title = string.Empty;
        Note = null;
        Message = null;
        OnPropertyChanged(nameof(HasPanel));
        OnPropertyChanged(nameof(AcceptedCount));
    }

    /// <summary>Adds the accepted tests to the modality suite's draft (made when there is none); returns how many were added.</summary>
    public int AddAccepted(out string suiteName)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can draft a suite from a standard.");
        var accepted = Rows.Where(r => r.Accept).Select(r => r.Test).ToList();
        suiteName = Modality;
        if (accepted.Count == 0) return 0;   // nothing accepted: no empty suite is made
        var suite = SuiteManager.GetSuiteByModality(Modality) ??
                    SuiteManager.CreateSuite(Modality, Modality, "Started from a standard.");
        suiteName = suite.Name;
        var draft = SuiteManager.GetDraft(suite.Id) ?? SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)?.Id);
        if (_openDraft() is { } open && open.VersionId == draft.Id)
        {
            AddTo(open.Definition, accepted);
            open.AcceptOutsideEdit();
            open.Flush();
        }
        else
        {
            var definition = SuiteDefinition.FromJson(draft.Definition);
            AddTo(definition, accepted);
            SuiteManager.SaveDraft(draft.Id, definition);
        }
        return accepted.Count;
    }

    private void AddTo(SuiteDefinition definition, List<StandardDraftTest> accepted)
    {
        var taken = new HashSet<string>(definition.Tests.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var t in definition.Tests)
            if (t.PreviousIds is { } previous) taken.UnionWith(previous);
        definition.Tests.AddRange(StandardDraft.ToSuiteTests(accepted, Title, taken));
    }

    [RelayCommand]
    private void AddToDraft()
    {
        var added = 0;
        var name = Modality;
        Message = Attempt(() => added = AddAccepted(out name), "The tests could not be added to the draft.")
                  ?? (added == 0 ? "Nothing was accepted, so nothing was added." : $"Added {added} test{(added == 1 ? "" : "s")} to the {name} suite's draft. Publish it from the Publish sheet after checking it.");
        if (added > 0) Close2();
    }

    private void Close2()
    {
        var keep = Message;
        Close();
        Message = keep;
    }
}
