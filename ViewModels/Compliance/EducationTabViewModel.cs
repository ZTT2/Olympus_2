using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Continuing education (Q41): typed credits, with the CBT items done counted at the rate an administrator sets.</summary>
public sealed class EducationTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private readonly Dictionary<int, EducationRow> _byId = [];
    private readonly Dictionary<string, int> _people = new(StringComparer.CurrentCultureIgnoreCase);

    public EducationTabViewModel(Func<DateTime>? today = null) : base("Continuing education")
    {
        _today = today ?? (() => DateTime.Today);
        var me = GlobalConfig.currentUser;
        if (me is { IsAdministrator: true })
            foreach (var user in UserManager.GetUsers().Where(Credentials.Holds)) _people[user.DisplayName] = user.UserId ?? 0;
        else if (me is not null) _people[me.DisplayName] = me.UserId ?? 0;
        Fields.Add(new ComplianceField("Person", FieldKind.Choice, _people.Keys.ToList()));
        Fields.Add(new ComplianceField("Completed", FieldKind.Date));
        Fields.Add(new ComplianceField("Title"));
        Fields.Add(new ComplianceField("Credits"));
        Fields.Add(new ComplianceField("Category"));
        Fields.Add(new ComplianceField("Provider"));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "Courses and meetings with their credits. Completed CBT items count too, at the number of credits an administrator sets for each item.";

    public override string EmptyText => "No entries yet. Add a course or a meeting below with its day and credits.";

    public override bool CanAdd => Credentials.Holds(GlobalConfig.currentUser);

    protected override IEnumerable<ComplianceRow> Read()
    {
        _byId.Clear();
        var me = GlobalConfig.currentUser;
        foreach (var row in Credentials.EducationFor(me))
        {
            _byId[row.Id] = row;
            yield return new ComplianceRow(row.Id, row.Title, $"{row.Person}, {row.Completed:d MMM yyyy}" + (string.IsNullOrWhiteSpace(row.Category) ? "" : $", {row.Category}"),
                row.Credits.ToString("0.##", CultureInfo.CurrentCulture) + " credits", "Info");
        }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows)
    {
        var me = GlobalConfig.currentUser;
        if (me?.UserId is not { } id || !Credentials.Holds(me)) return "";
        var today = _today();
        return "This year: " + Credentials.SummaryFor(me, id, new DateTime(today.Year, 1, 1), new DateTime(today.Year, 12, 31)).Text;
    }

    private int PersonId() => _people.TryGetValue(Text("Person"), out var id) ? id : throw new ArgumentException("Choose the person.");

    private double Credits() => double.TryParse(Text("Credits"), NumberStyles.Float, CultureInfo.CurrentCulture, out var v) || double.TryParse(Text("Credits"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
        ? v : throw new ArgumentException("Credits must be a number.");

    protected override void Add() => Credentials.SaveEducation(0, PersonId(), Date("Completed"), Text("Title"), Credits(), Text("Category"), Text("Provider"), Text("Notes"), GlobalConfig.currentUser!);

    protected override void Change(ComplianceRow row) => Credentials.SaveEducation(row.Id, PersonId(), Date("Completed"), Text("Title"), Credits(), Text("Category"), Text("Provider"), Text("Notes"), GlobalConfig.currentUser!);

    protected override void Remove(ComplianceRow row) => Credentials.DeleteEducation(row.Id, GlobalConfig.currentUser!);

    protected override void Fill(ComplianceRow row)
    {
        var e = _byId[row.Id];
        Field("Person").Text = _people.FirstOrDefault(p => p.Value == e.UserId).Key;
        Field("Completed").Date = e.Completed;
        Field("Title").Text = e.Title;
        Field("Credits").Text = e.Credits.ToString("0.##", CultureInfo.CurrentCulture);
        Field("Category").Text = e.Category;
        Field("Provider").Text = e.Provider;
        Field("Notes").Text = e.Notes;
    }
}
