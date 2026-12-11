using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.ViewModels;

// The row types of the Shielding page: the verifications list of the details pane, and the designs grid.

/// <summary>A shielding verification in the Shielding page's list: date, method, status and result.</summary>
public sealed class VerificationListRow : ObservableObject
{
    public VerificationListRow(ShieldingVerification verification) => Verification = verification;

    public ShieldingVerification Verification { get; }
    public string DateText => Verification.DateDisplay;
    public string MethodText => Verification.IsCheckSource && !string.IsNullOrWhiteSpace(Verification.SourceNuclide)
        ? $"Check source · {Verification.SourceNuclide}"
        : Verification.IsXRay && Verification.XrayKvp is { } kvp ? $"X-ray beam · {kvp.ToString(CultureInfo.CurrentCulture)} kVp" : Verification.Method;
    public string StatusText => Verification.IsSigned
        ? $"Signed{(Verification.Version > 1 ? $" · v{Verification.Version.ToString(CultureInfo.CurrentCulture)}" : "")}"
        : Verification.Status;
    /// <summary>Draft shows the Neutral badge; Complete and Signed show the Accent badge.</summary>
    public bool StatusIsFinal => !string.Equals(Verification.Status, "Draft", StringComparison.OrdinalIgnoreCase);
    public string ResultText => Verification.Result ?? "—";
    public string? ResultReason => Verification.ResultReason;
    public Controls.FloorplanMarkerState State => VerificationText.StateFor(Verification.Result, Verification.Points.Count > 0 || Verification.Result is not null);
    public Avalonia.Media.IBrush ResultBrush => Controls.FloorplanMarkerRenderer.BrushFor(State);
    public string? Surveyor => Verification.Surveyor;

    /// <summary>The survey failed: "Re-verify failed barriers…" shows (SHD.10).</summary>
    public bool HasFailedBarriers => Verification.Result == VerificationResults.Fail;

    /// <summary>The theme changed: the result colour is read again.</summary>
    public void RefreshThemeBrushes() => OnPropertyChanged(nameof(ResultBrush));
}

/// <summary>
/// A row of the Shielding page's designs grid: a shielding design, or one of its shielding verifications
/// (listed under the design).
/// </summary>
public sealed class ShieldingDocumentRow
{
    public ShieldingDocumentRow(ShieldingDesign design, IEnumerable<ShieldingVerification>? verifications)
    {
        Design = design;
        if (verifications is not null) ReplaceChildren(verifications);
    }

    private ShieldingDocumentRow(ShieldingDesign design, ShieldingVerification verification)
    {
        Design = design;
        Verification = verification;
        _text = new VerificationListRow(verification);
    }

    private readonly VerificationListRow? _text;

    /// <summary>The design of this row, or the design a verification row belongs to.</summary>
    public ShieldingDesign Design { get; }

    /// <summary>The verification of this row; null for a design row.</summary>
    public ShieldingVerification? Verification { get; }

    public bool IsVerification => Verification is not null;
    public System.Collections.ObjectModel.ObservableCollection<ShieldingDocumentRow> Children { get; } = new();

    public string Label => _text is null ? Design.Name ?? string.Empty : $"Verification · {_text.DateText} · {_text.MethodText}";
    public string? Revision => _text is null ? Design.RevisionDisplay : null;
    public string? Status => _text is null ? Design.Status : _text.StatusText;
    public string? StatusBadgeClass => _text is null
        ? ShieldingViewModel.DesignStatusBadgeClass(Design.Status)
        : _text.StatusIsFinal ? Controls.StatusBadgeCell.Accent : Controls.StatusBadgeCell.Neutral;
    public string? Result => _text is null ? null : _text.ResultText;
    public string? DateText => _text is null ? Design.ModifiedDisplay : _text.DateText;

    /// <summary>What a verification row shows, so rows are only replaced when something visible changed.</summary>
    internal string Key => Verification is null ? string.Empty : KeyOf(Verification);

    internal static string KeyOf(ShieldingVerification v)
    {
        var text = new VerificationListRow(v);
        return $"{v.Id}|{text.DateText}|{text.MethodText}|{text.StatusText}|{text.ResultText}";
    }

    internal void ReplaceChildren(IEnumerable<ShieldingVerification> verifications)
    {
        Children.Clear();
        foreach (var verification in verifications) Children.Add(new ShieldingDocumentRow(Design, verification));
    }
}
