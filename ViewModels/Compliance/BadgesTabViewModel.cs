using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// Staff badge doses (Q45): confidential. Administrators, and physicists an administrator gave the right for a site, read them; nobody else, and nothing here goes into a search, a notice, an export or the audit text.
/// The list shows what the account may open and says so when it holds none.
/// </summary>
public sealed class BadgesTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, BadgeLine> _byId = [];

    private readonly BadgeAccessTabViewModel? _access = GlobalConfig.currentUser is { IsAdministrator: true } ? new BadgeAccessTabViewModel() : null;

    public override ComplianceTabViewModel? Below => _access;

    private BadgeImportPanelViewModel? _import;

    public override BadgeImportPanelViewModel? ImportPanel => CanAdd ? _import ??= new BadgeImportPanelViewModel(_today, Reload) : null;

    public BadgesTabViewModel(Func<DateTime>? today = null) : base("Badge doses")
    {
        _today = today ?? (() => DateTime.Today);
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Period start", FieldKind.Date));
        Fields.Add(new ComplianceField("Period end", FieldKind.Date));
        Fields.Add(new ComplianceField("Name"));
        Fields.Add(new ComplianceField("Badge number"));
        Fields.Add(new ComplianceField("Group"));
        Fields.Add(new ComplianceField("Whole body (mSv)"));
        Fields.Add(new ComplianceField("Skin (mSv)"));
        Fields.Add(new ComplianceField("Lens (mSv)"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Badge results of your clients' staff, from a vendor's report. They are confidential: only administrators, and physicists an administrator gave the right for that site, can open them. " +
                                   "Results at Level I or Level II of the investigation levels are marked until you review them.";

    public override string EmptyText => "No badge results to show. A site shows here only when you are an administrator, or one gave you the right to read its badge doses. Add the first result below, or import a vendor report.";

    public override bool CanAdd => BadgeResults.OpenableSites(GlobalConfig.currentUser).Count > 0;

    private BadgeLevels Levels => BadgeLevels.Current();

    protected override IEnumerable<ComplianceRow> Read()
    {
        var me = GlobalConfig.currentUser;
        _access?.Reload();
        var open = BadgeResults.OpenableSites(me);
        _sites = SiteNames(open, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        ImportPanel?.SetSites(_sites);
        if (string.IsNullOrEmpty(Field("Site").Text) && _sites.Count == 1) Field("Site").Text = _sites.Keys.First();
        _byId.Clear();
        var names = _sites.ToDictionary(s => s.Value, s => s.Key);
        foreach (var line in BadgeResults.For(me, null, Sites))
        {
            var r = line.Result;
            _byId[r.Id] = line;
            var id = r.Id;
            var doses = string.Join(", ", new[] { r.DeepMsv is { } d ? $"body {d:0.##}" : null, r.ShallowMsv is { } s ? $"skin {s:0.##}" : null, r.LensMsv is { } l ? $"lens {l:0.##}" : null }.Where(x => x is not null)) + " mSv";
            var tone = line.Level == BadgeLevel.Level2 ? "Bad" : line.Level == BadgeLevel.Level1 ? "Warn" : "Ok";
            var status = line.Level == BadgeLevel.Below ? "Below Level I" : r.ReviewState.Length == 0 ? line.LevelText + ", to review" : $"{line.LevelText}, {r.ReviewText.ToLowerInvariant()}";
            var actions = new List<ComplianceAction>();
            if (line.Level != BadgeLevel.Below)
                actions.AddRange([Act("Reviewed", () => BadgeResults.Review(me, id, BadgeResults.Reviewed, null)), Act("Reported to RSO", () => BadgeResults.Review(me, id, BadgeResults.ReportedToRso, null)), Act("Clear", () => BadgeResults.Review(me, id, "", null))]);
            if (me is { IsAdministrator: true }) actions.Add(Act("Delete this import", () => AskTakeBack(r)));
            yield return new ComplianceRow(id, r.WearerName, $"{names.GetValueOrDefault(r.SiteId, "")}, {r.PeriodText}, {doses}", status, tone, Actions: actions);
        }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows) =>
        rows.Count == 0 ? "" : $"{rows.Count} result{(rows.Count == 1 ? "" : "s")}, {rows.Count(r => r.Tone != "Ok" && r.Status.EndsWith("to review", StringComparison.Ordinal))} to review. {Levels.LevelsText}";

    private static double? Dose(string text) => string.IsNullOrWhiteSpace(text) ? null
        : Olympus_2.Models.Dosimetry.DoseWorksheet.TryNumber(text, out var v) ? v : throw new ArgumentException($"\"{text}\" is not a dose.");

    private BadgeResult Build() => new(0, _sites.TryGetValue(Text("Site"), out var site) ? site : throw new ArgumentException("Choose the site."),
        Date("Period start") ?? throw new ArgumentException("Enter the first day of the period."), Date("Period end") ?? throw new ArgumentException("Enter the last day of the period."),
        Text("Name"), Text("Badge number"), Text("Group"), Dose(Text("Whole body (mSv)")), Dose(Text("Skin (mSv)")), Dose(Text("Lens (mSv)")), null, null, null, "", null, null, null);

    protected override void Add()
    {
        var result = Build();
        BadgeResults.Add(GlobalConfig.currentUser, result.SiteId, [result], null, _today());
    }

    protected override void Change(ComplianceRow row) => throw new InvalidOperationException("A result can't be changed. Delete it and add it again.");

    protected override string? DeleteQuestion(ComplianceRow row) =>
        _byId.TryGetValue(row.Id, out var line)
            ? $"Delete the result of {line.Result.WearerName} for {line.Result.PeriodText} at {_sites.FirstOrDefault(s => s.Value == line.Result.SiteId).Key}? Only this one result goes."
            : "Delete this result?";

    protected override void Remove(ComplianceRow row) => BadgeResults.DeleteOne(GlobalConfig.currentUser, row.Id);

    /// <summary>An import taken back (all results of the site for one period): an administrator's action, with its own question.</summary>
    private void AskTakeBack(BadgeResult r)
    {
        var count = _byId.Values.Count(l => l.Result.SiteId == r.SiteId && l.Result.PeriodStart >= r.PeriodStart && l.Result.PeriodEnd <= r.PeriodEnd);
        Ask($"Delete this whole import? {count} result{(count == 1 ? "" : "s")} of {_sites.FirstOrDefault(s => s.Value == r.SiteId).Key} for {r.PeriodText} go, reviewed ones too. This cannot be undone.",
            () => BadgeResults.DeletePeriod(GlobalConfig.currentUser, r.SiteId, r.PeriodStart, r.PeriodEnd));
    }

    protected override void Fill(ComplianceRow row) => throw new InvalidOperationException("A result can't be changed. Delete it and add it again.");
}
