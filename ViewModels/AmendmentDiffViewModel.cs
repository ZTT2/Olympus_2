using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A version of a signed test session in the Compare Versions pickers.</summary>
public sealed record VersionOption(int Version, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A line of Compare Versions: the test (on its first line only), what changed, before → after, and the amendment that changed it.</summary>
public sealed record AmendmentChangeRow(string Test, string Item, string Before, string After, string ChangedIn, bool IsStatus);

/// <summary>An amendment between the two versions: "Version 2 · 2026-04-01 14:20 · jsmith" and its reason.</summary>
public sealed record AmendmentRow(string Title, string Reason);

/// <summary>What Compare Versions reads: the audit entries of the test session and its results, the tests as they are now, and the
/// count of result entries that lost their link (amendments synced from another installation).</summary>
public sealed record AmendmentRecord(IReadOnlyList<AuditEntry> Entries, IReadOnlyList<(string TestId, string TestName)> Tests, long Unlinked);

/// <summary>
/// Compare Versions (glossary: amendment diff): what changed between two versions of an amended signed test session, rebuilt from the
/// audit trail by <see cref="AmendmentDiff"/>. Opens on the originally signed version (1) against the current one. Read-only.
/// </summary>
public sealed partial class AmendmentDiffViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly TestSession _session;
    private AmendmentRecord? _record;

    public AmendmentDiffViewModel(DialogManager dialog, TestSession session, Func<AmendmentRecord>? read = null)
    {
        _dialog = dialog;
        _session = session;
        var id = session.Id ?? 0;
        Hint = $"{session.TestType} of {session.TestDateDisplay} · {session.ProtocolName} · now version {session.Version.ToString(CultureInfo.CurrentCulture)}";
        _ = Loading.Run("the amendment record", read ?? (() => Read(id)), Apply);
    }

    /// <summary>Opens Compare Versions over <paramref name="dialog"/>'s host (registering the view the first time).</summary>
    public static void Show(DialogManager dialog, TestSession session)
    {
        try { dialog.Register<Olympus_2.Views.AmendmentDiffView, AmendmentDiffViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
        dialog.CreateDialog(new AmendmentDiffViewModel(dialog, session)).Dismissible().Show();
    }

    public static AmendmentRecord Read(int sessionId) => new(AuditTrail.ForTestSession(sessionId),
        TestManager.GetSession(sessionId)?.Results.Select(r => (r.TestId, r.TestName)).ToList() ?? new List<(string, string)>(),
        AuditTrail.UnlinkedResultChanges(sessionId));

    public string Title => "Compare Versions";
    public string Hint { get; }

    [ObservableProperty] private IReadOnlyList<VersionOption> _versions = Array.Empty<VersionOption>();
    [ObservableProperty] private VersionOption? _fromVersion;
    [ObservableProperty] private VersionOption? _toVersion;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasChanges), nameof(ShowNoChanges))]
    private IReadOnlyList<AmendmentChangeRow> _changes = Array.Empty<AmendmentChangeRow>();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAmendments))]
    private IReadOnlyList<AmendmentRow> _amendments = Array.Empty<AmendmentRow>();

    /// <summary>Set when the audit trail holds something this dialog can't show (no amendment record; changes from another installation).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? _note;

    public bool HasChanges => Changes.Count > 0;
    public bool ShowNoChanges => _record is not null && Changes.Count == 0;
    public bool HasAmendments => Amendments.Count > 0;
    public bool HasNote => !string.IsNullOrEmpty(Note);

    partial void OnFromVersionChanged(VersionOption? value) => Rebuild();
    partial void OnToVersionChanged(VersionOption? value) => Rebuild();

    private void Apply(AmendmentRecord record)
    {
        _record = record;
        var amendments = AmendmentDiff.Amendments(record.Entries);
        var options = new List<VersionOption> { new(1, $"Version 1 · signed {Day(_session.SignedDate)}{By(_session.SignedBy)}") };
        for (var v = 2; v <= _session.Version; v++)
        {
            var made = amendments.LastOrDefault(a => a.ToVersion == v);
            options.Add(new VersionOption(v, made is null ? $"Version {v.ToString(CultureInfo.CurrentCulture)}"
                : $"Version {v.ToString(CultureInfo.CurrentCulture)} · amended {Day(made.At)}{By(made.UserName)}"));
        }

        Versions = options;
        Note = amendments.Count == 0 ? "No amendment of this test is in the audit trail, so its earlier values can't be shown."
            : record.Unlinked > 0 ? "Some changes to results were made on another computer and synced here without their test: they are not listed."
            : null;
        FromVersion = options[0];
        ToVersion = options[^1];
        Rebuild();
    }

    private void Rebuild()
    {
        if (_record is null || FromVersion is null || ToVersion is null) return;
        var (from, to) = (FromVersion.Version, ToVersion.Version);
        Amendments = AmendmentDiff.AmendmentsBetween(_record.Entries, from, to)
            .Select(a => new AmendmentRow($"Version {a.ToVersion.ToString(CultureInfo.CurrentCulture)} · {Moment(a.At)} · {a.UserName}",
                string.IsNullOrWhiteSpace(a.Reason) ? "No reason recorded" : "Reason: " + a.Reason))
            .ToList();
        string? last = null;
        Changes = AmendmentDiff.Between(_record.Entries, from, to, _record.Tests)
            .Select(c =>
            {
                var first = !string.Equals(last, c.TestId, StringComparison.Ordinal);
                last = c.TestId;
                return new AmendmentChangeRow(first ? c.TestName : string.Empty, c.Item, c.Before ?? "(blank)", c.After ?? "(blank)",
                    $"v{c.ChangedIn.ToVersion.ToString(CultureInfo.CurrentCulture)} · {c.ChangedIn.UserName}", c.IsStatus);
            })
            .ToList();
    }

    private static DateTime Local(DateTime at) => at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
    private static string Day(DateTime? at) => at is { } d ? Local(d).ToIsoDay() : "—";
    private static string Moment(DateTime at) => Local(at).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    private static string By(string? name) => string.IsNullOrWhiteSpace(name) ? string.Empty : " by " + name;

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
