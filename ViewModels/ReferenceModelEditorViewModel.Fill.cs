using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>A value Fill from Document proposes, with Accept and Skip.</summary>
public sealed class SpecProposalRow(SpecProposal proposal, IRelayCommand accept, IRelayCommand skip)
{
    public SpecProposal Proposal { get; } = proposal;
    public string Label => Proposal.Label;
    public string Value => Proposal.Value;
    public string Detail => string.Join(" · ", new[] { Proposal.PageText, IsAiMade ? "AI-made (Claude): check it" : "Rules" }
        .Where(s => s.Length > 0));

    /// <summary>True when the Claude API proposed the value: shown as AI-made, so the user checks it before Accept.</summary>
    public bool IsAiMade => Proposal.Reader == SpecProposal.ClaudeReader;

    public string? Evidence => Proposal.Evidence;
    public IRelayCommand Accept { get; } = accept;
    public IRelayCommand Skip { get; } = skip;
}

/// <summary>
/// Fill from Document (RES.06): read a spec-sheet PDF from Resources and propose values for the model's empty fields, each with its
/// page. The rules always read; with a Claude API key set on this computer, the Claude API reads too (spec sheet text only). An
/// accepted value goes into the form with its source (RES.05: "Spec sheet p. 4"); nothing is saved until Save.
/// </summary>
public partial class ReferenceModelEditorViewModel
{
    private readonly Dictionary<string, FieldSource> _acceptedSources = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The PDF documents of the model's modality and General, to read from.</summary>
    public IReadOnlyList<ResourceItem> FillDocuments => _fillDocuments ??= LoadFillDocuments();

    private IReadOnlyList<ResourceItem>? _fillDocuments;

    private IReadOnlyList<ResourceItem> LoadFillDocuments()
    {
        try
        {
            return ReferenceDataManager.GetResources()
                .Where(r => (string.Equals(r.Modality, Modality, StringComparison.OrdinalIgnoreCase) || r.Modality == ModalityGroup.General) &&
                            r.HasFile && string.Equals(Path.GetExtension(r.FilePath), ".pdf", StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not list the documents for Fill from Document", e);
            return Array.Empty<ResourceItem>();
        }
    }

    public bool HasFillDocuments => FillDocuments.Count > 0;

    [ObservableProperty] private ResourceItem? _fillDocument;

    [ObservableProperty] private bool _isReadingDocument;

    [ObservableProperty] private string? _fillMessage;

    public ObservableCollection<SpecProposalRow> Proposals { get; } = new();

    /// <summary>Reads the chosen document and lists what it proposes for the empty fields.</summary>
    [RelayCommand]
    private async Task ReadDocument()
    {
        Proposals.Clear();
        FillMessage = null;
        if (FillDocument is not { } document) return;
        if (document.ResolvedFile is not { } file)
        {
            FillMessage = "The document's file could not be found.";
            return;
        }

        IsReadingDocument = true;
        try
        {
            var pages = await Task.Run(() => PdfText.PageTexts(File.ReadAllBytes(file)));
            var fields = ReferenceModelSchema.FieldsFor(Modality, UnitType).ToList();
            var filled = ReferenceFieldSections.All(Sections, MoreSections).ToDictionary(e => e.Field.Key, e => e.EffectiveValue);
            var proposals = SpecSheetExtractor.Extract(pages, fields, filled);
            var note = "";
            if (ClaudeClient.HasKey)
            {
                try
                {
                    var empty = fields.Where(f => f.Kind != ReferenceFieldKind.Link && string.IsNullOrWhiteSpace(filled.GetValueOrDefault(f.Key))).ToList();
                    var fromClaude = await ClaudeSpecReader.ReadAsync(pages, empty);
                    // The Claude API reads first; the rules fill the fields it left out.
                    proposals = fromClaude.Concat(proposals.Where(p => fromClaude.All(c => c.Key != p.Key))).ToList();
                }
                catch (HttpRequestException e)
                {
                    LogService.Warn("The Claude API could not read the spec sheet", e);
                    note = " The Claude API could not be reached, so these come from the rules alone.";
                }
                catch (TaskCanceledException e)
                {
                    LogService.Warn("The Claude API did not answer in time", e);
                    note = " The Claude API did not answer in time, so these come from the rules alone.";
                }
            }

            foreach (var proposal in proposals) Proposals.Add(RowFor(proposal, document));
            FillMessage = (Proposals.Count == 0
                ? "Nothing in the document matched an empty field. A scanned sheet has no text to read."
                : $"{Proposals.Count} values found. Accept the right ones; nothing is saved until you Save.") +
                          (Proposals.Any(p => p.IsAiMade) ? " Values marked AI-made come from the Claude API: check each one against the sheet." : "") +
                          note;
        }
        catch (IOException e)
        {
            LogService.Warn("Could not read the spec sheet", e);
            FillMessage = "The document could not be read.";
        }
        finally
        {
            IsReadingDocument = false;
        }
    }

    private SpecProposalRow RowFor(SpecProposal proposal, ResourceItem document)
    {
        SpecProposalRow? row = null;
        row = new SpecProposalRow(proposal,
            new RelayCommand(() => AcceptProposal(row!, document)),
            new RelayCommand(() => Proposals.Remove(row!)));
        return row;
    }

    private void AcceptProposal(SpecProposalRow row, ResourceItem document)
    {
        var proposal = row.Proposal;
        foreach (var editor in ReferenceFieldSections.All(Sections, MoreSections)) _values[editor.Field.Key] = editor.EffectiveValue;
        _values[proposal.Key] = proposal.Value;
        (Sections, MoreSections) = ReferenceFieldSections.Build(ReferenceModelSchema.FieldsFor(Modality, UnitType),
            f => _values.GetValueOrDefault(f.Key), target => ReferenceFieldSections.SafeLinks(_linkSource, target, UnitType));
        _acceptedSources[proposal.Key] = new FieldSource(FieldSourceKind.Document, proposal.Value, document.Uid, proposal.Page,
            document.Title, GlobalConfig.currentUser?.DisplayName, ReferenceFieldSources.Day(DateTime.Today));
        AttachSources();   // the field's pill shows the page now (RES.05)
        Proposals.Remove(row);
    }

    /// <summary>On save: the accepted values that are still in the form keep their document source.</summary>
    private void ApplyAcceptedSources(ReferenceModel model)
    {
        foreach (var (key, source) in _acceptedSources)
            if (string.Equals(model[key]?.Trim(), source.Value?.Trim(), StringComparison.Ordinal)) model.Sources.Set(key, source);
    }
}
