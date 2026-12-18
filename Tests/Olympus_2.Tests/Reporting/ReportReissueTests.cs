using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Reporting;

/// <summary>B3.11: bulk reissue of signed reports made with an older template version, as amendments.</summary>
public class ReportReissueTests
{
    private static int Publish(int templateId, string text)
    {
        var draft = ReportTemplateManager.CreateDraft(templateId, null);
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        Assert.True(ReportTemplateManager.Publish(draft.Id, text).Published);
        return draft.Id;
    }

    private static int SignedSession(Units unit, int templateVersionId, DateTime date, bool sign = true)
    {
        var session = TestingTestData.CompleteSession(unit, date);
        Db.Execute("UPDATE TestSessions SET TemplateVersionID = $v WHERE ID = $id", ("$v", templateVersionId), ("$id", session.Id));
        if (sign) TestManager.Sign(session.Id!.Value, "Dana Reyes", "DABR");
        return session.Id!.Value;
    }

    [Fact]
    public void Signed_reports_of_older_versions_are_listed_and_reissued_with_the_newest_as_amendments()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var template = ReportTemplateManager.CreateTemplate("Reissue " + Guid.NewGuid().ToString("N"), "Any", null);
            var v1 = Publish(template.Id, "Limits follow the 2012 manual.");
            var old = SignedSession(unit, v1, new DateTime(2026, 10, 1));
            var draftOnly = SignedSession(unit, v1, new DateTime(2026, 10, 2), sign: false);
            var v2 = Publish(template.Id, "Limits follow the 2017 manual.");
            var current = SignedSession(unit, v2, new DateTime(2026, 11, 1));
            var before = TestManager.GetSession(old)!;

            Assert.Equal(v2, ReportReissue.Target(template.Id)!.Id);
            var candidate = Assert.Single(ReportReissue.Candidates(template.Id));
            Assert.Equal((old, 1), (candidate.SessionId, candidate.FromVersionNumber));

            var outcomes = ReportReissue.Reissue(new[] { old, current, draftOnly }, v2, "Corrected the reference edition", DateTime.UtcNow);

            Assert.Equal(new[] { true, false, false }, outcomes.Select(o => o.Reissued));
            Assert.Equal("The report already uses this version.", outcomes[1].Problem);
            Assert.Equal("The test is not signed.", outcomes[2].Problem);
            var after = TestManager.GetSession(old)!;
            Assert.Equal(v2, after.TemplateVersionID);
            Assert.Equal(before.Version + 1, after.Version);
            Assert.Equal(before.SignedBy, after.SignedBy);
            Assert.Equal(before.SignedDate, after.SignedDate);
            Assert.Equal(before.Results.Select(r => (r.TestId, r.ResultValue, r.Status)), after.Results.Select(r => (r.TestId, r.ResultValue, r.Status)));
            var audit = AuditTrail.For("TestSession", old.ToString());
            Assert.Contains(audit, e => e.Action == AuditTrail.Amended && e.Field == "Reason" && e.NewValue == "Corrected the reference edition");
            Assert.Contains(audit, e => e.Field == "Report template version" && e.OldValue!.StartsWith("version 1") && e.NewValue!.StartsWith("version 2"));
            Assert.Empty(ReportReissue.Candidates(template.Id));
        }
    }

    [Fact]
    public void A_reason_is_needed_and_an_account_that_cannot_sign_is_refused()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var template = ReportTemplateManager.CreateTemplate("Reissue " + Guid.NewGuid().ToString("N"), "Any", null);
            var v1 = Publish(template.Id, "One");
            var id = SignedSession(unit, v1, new DateTime(2026, 10, 1));
            var v2 = Publish(template.Id, "Two");

            Assert.Throws<ArgumentException>(() => ReportReissue.Reissue(new[] { id }, v2, " ", DateTime.UtcNow));
            GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };
            try
            {
                Assert.ThrowsAny<UnauthorizedAccessException>(() => ReportReissue.Reissue(new[] { id }, v2, "Fix", DateTime.UtcNow));
            }
            finally
            {
                SignInAsAdmin();
            }

            Assert.Equal(v1, TestManager.GetSession(id)!.TemplateVersionID);
        }
    }

    [AvaloniaFact]
    public async Task The_dialog_saves_the_originals_first_and_a_cancelled_save_reissues_nothing()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var template = ReportTemplateManager.CreateTemplate("Reissue " + Guid.NewGuid().ToString("N"), "Any", null);
            var v1 = Publish(template.Id, "One");
            SignedSession(unit, v1, new DateTime(2026, 10, 1));
            SignedSession(unit, v1, new DateTime(2026, 10, 3));
            Publish(template.Id, "Two");
            var applied = new List<IReadOnlyList<int>>();
            string? savedName = null;
            var dialog = new ReissueReportsViewModel(new DialogManager(), template, ReportReissue.Target(template.Id), ReportReissue.Candidates(template.Id))
            {
                MakeZip = (reports, _, _) => Task.FromResult(new byte[reports.Count]),
                SaveZip = (_, name, _) => Task.FromResult<string?>(null),
                Apply = (ids, _, _) =>
                {
                    applied.Add(ids);
                    return ids.Select(i => new ReissueOutcome(i, true, null)).ToList();
                }
            };

            Assert.Equal("Reissue 2 Reports", dialog.PrimaryText);
            await dialog.ReissueCommand.ExecuteAsync(null);
            Assert.NotNull(dialog.ValidationMessage);   // no reason yet

            dialog.Reason = "Corrected";
            await dialog.ReissueCommand.ExecuteAsync(null);
            Assert.Empty(applied);   // the Save dialog was cancelled

            dialog.SaveZip = (_, name, _) => Task.FromResult<string?>(savedName = name);
            dialog.Rows[0].IsChosen = false;
            await dialog.ReissueCommand.ExecuteAsync(null);
            Assert.Single(Assert.Single(applied));
            Assert.Contains("before reissue", savedName);
            Assert.StartsWith("1 report reissued with version 2", dialog.ResultText);
        }
    }
}
