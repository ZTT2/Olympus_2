using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The CT worksheet's Protocol box (DOS-10): the ticked units' CT clinical protocols; choosing one shows its reference
/// CTDIvol (the ACR values when mapped, else its practice level) beside the CTDIvol typed, with a pill. Only for the
/// worksheet; the report does not store the protocol.
/// </summary>
public partial class DoseReportEditorViewModel
{
    private readonly Func<int, IReadOnlyList<ClinicalProtocol>>? _protocolsOf;

    /// <summary>A unit's clinical protocols (the page gives <c>ClinicalProtocols.GetForUnit</c>); none without it. CT protocols not retired are offered.</summary>
    public Func<int, IReadOnlyList<ClinicalProtocol>>? ProtocolsOf
    {
        get => _protocolsOf;
        init
        {
            _protocolsOf = value;
            LoadProtocols();
        }
    }

    /// <summary>The ticked units' CT protocols, by name.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProtocolBox))]
    private IReadOnlyList<ClinicalProtocol> _protocolChoices = Array.Empty<ClinicalProtocol>();

    [ObservableProperty] private ClinicalProtocol? _selectedProtocol;

    partial void OnSelectedProtocolChanged(ClinicalProtocol? value) => UpdateProtocolCheck();

    /// <summary>The worksheet asks for a CTDIvol and a ticked unit has CT protocols.</summary>
    public bool HasProtocolBox => ProtocolChoices.Count > 0 && Fields.Any(f => f.Field.Key == "ctdi");

    /// <summary>"Reference 25 mGy" (or the practice level); empty with no protocol chosen or nothing to compare with.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProtocolCheck))]
    private string? _protocolReference;

    [ObservableProperty] private string? _protocolPill;
    [ObservableProperty] private string? _protocolTone;

    public bool HasProtocolCheck => !string.IsNullOrEmpty(ProtocolReference);

    /// <summary>Lists the ticked units' CT protocols again; keeps the chosen one when still listed.</summary>
    private void LoadProtocols()
    {
        var found = new List<ClinicalProtocol>();
        if (ProtocolsOf is { } of)
            foreach (var id in UnitPicker.Selected.Select(c => c.Unit.id).OfType<int>())
                Attempt(() => found.AddRange(of(id)), "Couldn't load the unit's clinical protocols.");
        var list = found
            .Where(p => p.Kind == ClinicalProtocolKind.Ct && !p.IsRetired)
            .GroupBy(p => p.Id).Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var keep = SelectedProtocol?.Id;
        ProtocolChoices = list;
        SelectedProtocol = list.FirstOrDefault(p => p.Id == keep);
        UpdateProtocolCheck();
        LoadTubeOutput();   // DOS.12: the ticked unit's last measured tube output
        LoadDisplayFactors();   // B3.07: the ticked unit's KAP and Ka,r display factors
    }

    /// <summary>The chosen protocol's reference against the CTDIvol typed (and the phantom, when typed).</summary>
    private void UpdateProtocolCheck()
    {
        OnPropertyChanged(nameof(HasProtocolBox));
        string? Input(string key) => Fields.FirstOrDefault(f => f.Field.Key == key)?.Value?.Trim();
        if (SelectedProtocol is not { } p || !HasProtocolBox)
        {
            ProtocolReference = ProtocolPill = ProtocolTone = null;
            return;
        }

        var phantom = Input("phantom") is { Length: > 0 } ph ? ph + " cm" : null;
        var check = p.CheckDose(Input("ctdi"), phantom);
        if (check.Reference is not { } reference)
        {
            ProtocolReference = "No ACR mapping or practice level to compare with.";
            ProtocolPill = ProtocolTone = null;
            return;
        }

        ProtocolReference = $"{(check.IsAcr ? "ACR reference" : "Practice level")} {CtProtocols.FormatMgy(reference)}";
        (ProtocolPill, ProtocolTone) = check.Status switch
        {
            CtdiStatus.NotEntered => ((string?)null, (string?)null),
            CtdiStatus.ExceedsPassFail => ("Over pass/fail", StatusBadgeCell.Bad),
            CtdiStatus.AboveReference => ("Above reference", StatusBadgeCell.Warn),
            _ => ("Within reference", StatusBadgeCell.Ok)
        };
    }
}
