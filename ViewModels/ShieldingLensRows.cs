using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.ViewModels;

/// <summary>
/// One design of the Shielding page's designs list (SHD-01): its site, room and unit, method, revision, status pill, latest
/// verification pill and last change. <paramref name="Verifications"/> are the design's, newest first.
/// </summary>
public sealed record ShieldingLensRow(ShieldingDesign Design, Sites Site, Units Unit, IReadOnlyList<ShieldingVerification> Verifications,
    bool NeedsReview)
{
    public int DesignId => Design.DesignID ?? 0;
    public int SiteId => Site.SiteID ?? 0;
    public int UnitId => Unit.id ?? 0;
    public string SiteName => Site.Name?.Trim() ?? string.Empty;

    /// <summary>"Rm 114 · CT · Siemens SOMATOM go.Up": the room first, as a physicist finds it on site.</summary>
    public string RoomUnitText => ShieldingLens.RoomUnit(Unit);

    public string DesignName => Design.Name ?? "Shielding design";
    public string MethodText => ShieldingLens.MethodText(Design.EffectiveCalculationMethod);
    public string RevisionText => Design.Revision?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "—";
    public ShieldingPill Status => ShieldingPills.Design(Design.Status);
    public ShieldingPill Latest => ShieldingPills.Latest(Verifications, Design.Status);
    public bool IsVerified => ShieldingPills.IsVerified(Verifications);
    public DateTime? Modified => Design.ModifiedDate ?? Design.CreatedDate;
    public string ModifiedText => Modified?.ToIsoDay() ?? "—";
}

/// <summary>One verification of the Shielding page's verifications view (SHD-08), with its design's site, room and unit.</summary>
public sealed record ShieldingVerificationLensRow(ShieldingVerification Verification, ShieldingLensRow Design)
{
    public string DateText => Verification.Date.ToIsoDay();
    public string SiteName => Design.SiteName;
    public string RoomUnitText => Design.RoomUnitText;
    public string DesignName => Design.DesignName;
    public string MethodText => Verification.Method;
    public ShieldingPill Result => ShieldingPills.Result(Verification);
    public string StatusText => Verification.IsSigned ? $"Signed {Verification.SignedDate?.ToIsoDay()}" : Verification.Status;
    public string SurveyorText => Verification.Surveyor ?? "—";
}

/// <summary>A shielded room of one site for the Rooms view (SHD-07): the unit, its newest design and that design's state pill.</summary>
public sealed record ShieldingRoomTile(Units Unit, ShieldingLensRow? Design, System.Windows.Input.ICommand? OpenCommand = null)
{
    public string ToolTip => Design is null ? $"{Room}: no shielding design yet. Click to start one." : $"{Room}: {Design.DesignName}. Click to open it.";
    public bool IsGood => State.Tone == Controls.StatusBadgeCell.Ok;
    public bool IsWarn => State.Tone == Controls.StatusBadgeCell.Warn;
    public bool IsBad => State.Tone == Controls.StatusBadgeCell.Bad;
    public bool IsQuiet => State.Tone == Controls.StatusBadgeCell.Neutral;

    public string Room => string.IsNullOrWhiteSpace(Unit.Room) ? "No room" : Unit.Room.Trim();
    public string UnitText => $"{Modalities.Normalize(Unit.Modality) ?? Unit.Modality} · {Units.MakeModelLabel(Unit)}";

    /// <summary>No design, Draft, Approved · not verified, Verified pass, Verified fail (or inconclusive).</summary>
    public ShieldingPill State => ShieldingLens.RoomState(Design);
}

/// <summary>The words of the Shielding page's cross-site views.</summary>
public static class ShieldingLens
{
    public static string RoomUnit(Units unit)
    {
        var parts = new[] { unit.Room?.Trim(), Modalities.Normalize(unit.Modality) ?? unit.Modality, Units.MakeModelLabel(unit) };
        return string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.CurrentCultureIgnoreCase));
    }

    /// <summary>A calculation method in a few words ("NCRP 147 CT", "Nuclear medicine (TG-108)", "Outside design").</summary>
    public static string MethodText(string method) => method switch
    {
        ShieldingOptions.MethodNuclearMedicine => "Nuclear medicine (TG-108)",
        ShieldingOptions.MethodOutside => "Outside design",
        _ => method
    };

    public static ShieldingPill RoomState(ShieldingLensRow? design)
    {
        if (design is null) return new("No design", Controls.StatusBadgeCell.Bad);
        var approved = design.Status.Text == ShieldingManager.ApprovedStatus;
        var latest = design.Verifications.FirstOrDefault()?.Result;
        return latest switch
        {
            VerificationResults.Pass => new("Verified pass", Controls.StatusBadgeCell.Ok),
            VerificationResults.Fail => new("Verified fail", Controls.StatusBadgeCell.Bad),
            VerificationResults.Inconclusive or VerificationResults.Incomplete => new($"Verified {latest.ToLowerInvariant()}", Controls.StatusBadgeCell.Warn),
            _ when approved => new("Approved · not verified", Controls.StatusBadgeCell.Warn),
            _ => new(design.Status.Text, Controls.StatusBadgeCell.Neutral)
        };
    }
}
