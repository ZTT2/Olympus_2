using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Records;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Ideas wave CBT: captions (CBT.05), chapters (CBT.06), My Note (CBT.07), My Saved (CBT.08), text versions (CBT.10), questions
/// (CBT.11), Read first (CBT.12), search preview (CBT.13), related items (CBT.14), tags (CBT.15) and the section PDF (CBT.17).
/// </summary>
public class CbtIdeasTests
{
    // ------------------------------------------------------------------ captions and chapters (pure)

    [Fact]
    public void Srt_and_vtt_captions_are_read_in_time_order_without_tags()
    {
        const string srt = "1\r\n00:00:01,000 --> 00:00:03,500\r\n<i>Beam</i> hardening\r\n\r\n2\r\n00:00:04,000 --> 00:00:06,000\r\nRing artifacts\r\n";
        const string vtt = "WEBVTT\n\n00:01.000 --> 00:03.500\nBeam hardening\n\n01:00:04.000 --> 01:00:06.000 align:start\nLate line\n";

        var cues = CbtCaptions.Parse(srt);
        Assert.Equal(2, cues.Count);
        Assert.Equal(new CaptionCue(1000, 3500, "Beam hardening"), cues[0]);
        Assert.Equal("Ring artifacts", CbtCaptions.At(cues, 5000)?.Text);
        Assert.Null(CbtCaptions.At(cues, 3800));
        Assert.Equal("Beam hardening Ring artifacts", CbtCaptions.PlainText(cues));

        var web = CbtCaptions.Parse(vtt);
        Assert.Equal(2, web.Count);
        Assert.Equal(3_604_000, web[1].StartMs);
        Assert.True(CbtCaptions.IsCaptionFile("talk.VTT"));
        Assert.False(CbtCaptions.IsCaptionFile("talk.mp4"));
    }

    [Fact]
    public void Chapters_parse_sort_report_bad_lines_and_format_back()
    {
        var (chapters, problems) = CbtChapters.Read("6:20 Ring artifacts\n0:00 Beam hardening\n\nnot a time\n1:02:03 Late");

        Assert.Equal(["Beam hardening", "Ring artifacts", "Late"], chapters.Select(c => c.Title));
        Assert.Equal([0, 380, 3723], chapters.Select(c => c.Seconds));
        Assert.Equal(["not a time"], problems);
        Assert.Equal("Ring artifacts", CbtChapters.At(chapters, 400)?.Title);
        Assert.Equal("1:02:03", chapters[2].TimeText);
        Assert.Equal("0:00 Beam hardening\n6:20 Ring artifacts\n1:02:03 Late", CbtChapters.Format(chapters)?.ReplaceLineEndings("\n"));
        Assert.Null(CbtChapters.Format([]));
    }

    [Fact]
    public void Chapters_are_saved_only_on_a_video_or_sound()
    {
        using var db = TestDatabase.Create();
        var video = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Video, "CT artifacts", Url: "https://example.org/v",
            Chapters: "6:20 Ring artifacts\n0:00 Beam hardening"));
        var text = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Notes", Body: "x", Chapters: "0:00 Ignored"));

        Assert.Equal("0:00 Beam hardening\n6:20 Ring artifacts", CbtLibrary.Get(video)!.Chapters?.ReplaceLineEndings("\n"));
        Assert.Null(CbtLibrary.Get(text)!.Chapters);
    }

    [Fact]
    public void Search_index_and_chapter_results_find_chapter_titles()
    {
        var video = new CbtNode(7, CbtLibraries.Physics, null, CbtKinds.Video, "CT artifacts", Chapters: "0:00 Beam hardening\n6:20 Ring artifacts");
        var extras = CbtExtras.Empty with
        {
            Tags = new Dictionary<int, List<string>> { [7] = ["dosimetry"] },
            Notes = new Dictionary<int, string> { [7] = "ask Dana about phantoms" },
            CaptionText = new Dictionary<int, string> { [7] = "streaks between dense objects" }
        };

        var index = CbtViewModel.BuildIndex([video], extras);
        foreach (var word in new[] { "Ring artifacts", "dosimetry", "phantoms", "streaks" }) Assert.Contains(word, index[7]);

        var result = CbtViewModel.WithMatch(new CbtSearchResult("CT artifacts", "Physics", "Video", default, CbtLibraries.Physics, null, 7),
            index[7], ["ring"]);
        Assert.Equal("Ring", result.MatchText);
        Assert.True(result.HasMatch);
    }

    // ------------------------------------------------------------------ My Saved, My Note, questions

    [Fact]
    public void Saved_items_are_per_account_newest_first_and_go_with_the_item()
    {
        using var db = TestDatabase.Create();
        var a = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Text, "A", Body: "a"));
        var b = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Text, "B", Body: "b"));

        var saver = TestUsers.AddAccount("cbt-saver", AccessLevels.Physicist);
        var me = saver.UserId!.Value;
        Assert.Throws<UnauthorizedAccessException>(() => CbtSaved.SetSaved(me, a, true));   // only for the signed-in account
        GlobalConfig.currentUser = saver;
        try
        {
            CbtSaved.SetSaved(me, a, true);
            CbtSaved.SetSaved(me, b, true);
            CbtSaved.SetSaved(me, b, true);
            Assert.Equal([b, a], CbtSaved.SavedBy(me));
            Assert.Empty(CbtSaved.SavedBy(me + 1));
            Assert.Throws<UnauthorizedAccessException>(() => CbtSaved.SetSaved(me + 1, a, true));

            CbtSaved.SetSaved(me, a, false);
            Assert.Equal([b], CbtSaved.SavedBy(me));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
        CbtLibrary.Delete(b);
        Assert.Empty(CbtSaved.SavedBy(me));
    }

    [Fact]
    public void A_trainee_keeps_one_private_note_and_asks_questions_but_never_pins()
    {
        using var db = TestDatabase.Create();
        var item = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Text, "Primary survey", Body: "ABC"));
        var trainee = TestUsers.AddAccount("cbt-trainee", AccessLevels.Trainee);
        var client = TestUsers.AddAccount("cbt-client", AccessLevels.Client);
        var physicist = TestUsers.AddAccount("cbt-phys", AccessLevels.Physicist);

        RecordComments.SetPrivateNote(CbtLibrary.Entity, item, "first", trainee);
        RecordComments.SetPrivateNote(CbtLibrary.Entity, item, "second", trainee);
        Assert.Equal("second", RecordComments.PrivateNotesOf(CbtLibrary.Entity, trainee.UserId!.Value)[item]);
        Assert.Empty(RecordComments.PrivateNotesOf(CbtLibrary.Entity, physicist.UserId!.Value));
        Assert.Empty(RecordComments.ThreadsOf(CbtLibrary.Entity));                     // a note is not a question

        RecordComments.SetPrivateNote(CbtLibrary.Entity, item, "  ", trainee);
        Assert.Empty(RecordComments.PrivateNotesOf(CbtLibrary.Entity, trainee.UserId!.Value));

        Assert.False(RecordComments.CanComment(trainee, CbtLibrary.Entity, CommentKind.Pinned));
        Assert.False(RecordComments.CanComment(trainee, "CalendarTask", CommentKind.Comment));
        Assert.False(RecordComments.CanComment(client, CbtLibrary.Entity, CommentKind.Comment));
        Assert.Throws<UnauthorizedAccessException>(() => RecordComments.SetPrivateNote(CbtLibrary.Entity, item, "x", client));

        var since = DateTime.Now.AddMinutes(-1);
        RecordComments.Add(CbtLibrary.Entity, item, CommentKind.Comment, "Why ABC first?", trainee);
        RecordComments.Add(CbtLibrary.Entity, item, CommentKind.Comment, "Airway kills first.", physicist);

        var answers = RecordComments.AnswersTo(trainee, CbtLibrary.Entity, since);
        Assert.Equal("Airway kills first.", Assert.Single(answers).Body);
        Assert.Empty(RecordComments.AnswersTo(physicist, CbtLibrary.Entity, since));      // the asker wrote before the physicist
        Assert.Equal(2, RecordComments.ThreadsOf(CbtLibrary.Entity).Count);
    }

    [Fact]
    public void An_answer_to_a_cbt_question_is_one_bell_notice_that_opens_the_cbt_page()
    {
        var at = new DateTime(2026, 12, 11, 9, 0, 0);
        var answer = new RecordComment(41, CbtLibrary.Entity, 7, CommentKind.Comment, 2, "Dana Lee", at, "Airway kills first.");
        var sources = Olympus_2.Services.Notifications.NotificationSources.Empty with { CbtAnswers = [answer] };

        var item = Assert.Single(Olympus_2.ViewModels.Notifications.NotificationBuilder.Build(sources, at.AddHours(1)),
            i => i.Key == "mention:41");
        Assert.Equal("Dana Lee answered your CBT question", item.Title);

        var both = sources with { Mentions = [answer] };                             // a mention too: shown once
        Assert.Single(Olympus_2.ViewModels.Notifications.NotificationBuilder.Build(both, at.AddHours(1)), i => i.Key == "mention:41");
    }

    // ------------------------------------------------------------------ text versions

    [Fact]
    public void Changing_a_text_keeps_the_old_one_and_restore_brings_it_back()
    {
        using var db = TestDatabase.Create();
        var id = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "HVL", Body: "version one"));
        var node = CbtLibrary.Get(id)!;

        CbtLibrary.Update(node with { Title = "HVL (renamed)" });                       // a title change keeps no version
        Assert.Empty(CbtTextVersions.Of(id));

        CbtLibrary.Update(CbtLibrary.Get(id)! with { Body = "version two" });
        var version = Assert.Single(CbtTextVersions.Of(id));
        Assert.Equal("version one", version.Body);

        CbtTextVersions.Restore(version.Id);
        Assert.Equal("version one", CbtLibrary.Get(id)!.Body);
        Assert.Equal(["version two", "version one"], CbtTextVersions.Of(id).Select(v => v.Body));   // the restore can be undone the same way

        CbtLibrary.Delete(id);
        Assert.Empty(CbtTextVersions.Of(id));
    }

    // ------------------------------------------------------------------ related items, tags, test links

    [Fact]
    public void Related_items_share_words_pins_come_first_and_hidden_ones_never_show()
    {
        var all = new List<CbtNode>
        {
            new(1, CbtLibraries.Physics, null, CbtKinds.Section, "CT"),
            new(2, CbtLibraries.Physics, 1, CbtKinds.Text, "Beam hardening artifacts"),
            new(3, CbtLibraries.Physics, 1, CbtKinds.Text, "Ring artifacts in detectors"),
            new(4, CbtLibraries.Physics, null, CbtKinds.Text, "Beam hardening correction"),
            new(5, CbtLibraries.Physics, null, CbtKinds.Text, "Shielding walls"),
            new(6, CbtLibraries.Physics, 2, CbtKinds.Text, "Beam hardening addendum"),
        };
        var index = all.ToDictionary(n => n.Id, n => n.Title);

        var found = CbtRelated.Find(all, all[1], index, []);
        Assert.Equal([4], found.Select(n => n.Id));                                    // its own addendum and one-word matches are left out

        var pinned = CbtRelated.Find(all, all[1], index, [new CbtRelatedChoice(2, 5, CbtRelatedChoice.Pin), new CbtRelatedChoice(2, 4, CbtRelatedChoice.Hide)]);
        Assert.Equal([5], pinned.Select(n => n.Id));
    }

    [Fact]
    public void A_related_choice_keeps_one_row_per_pair_and_the_audit_trail_names_the_item()
    {
        using var db = TestDatabase.Create();
        var item = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Beam hardening", Body: "x"));
        var related = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Ring artifacts", Body: "y"));

        CbtRelated.Choose(item, related, CbtRelatedChoice.Pin);
        var id = Db.Query("SELECT ID FROM CbtRelatedLinks", r => r.GetInt64(0)).Single();
        CbtRelated.Choose(item, related, CbtRelatedChoice.Hide);
        Assert.Equal((id, CbtRelatedChoice.Hide), Db.Query("SELECT ID, Kind FROM CbtRelatedLinks", r => (r.GetInt64(0), r.GetString(1))).Single());
        Assert.Contains(Db.Query("SELECT NewValue FROM AuditLog WHERE Field = 'Related'", r => r.GetString(0)), v => v.Contains("\"Ring artifacts\"", StringComparison.Ordinal));

        CbtRelated.Choose(item, related, null);
        Assert.Empty(CbtRelated.AllChoices());
    }

    [Fact]
    public void Text_versions_are_all_kept_and_the_history_shows_the_newest()
    {
        using var db = TestDatabase.Create();
        var item = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Notes", Body: "v0"));
        for (var i = 1; i <= CbtTextVersions.MaxVersions + 2; i++)
            CbtLibrary.Update(CbtLibrary.Get(item)! with { Body = "v" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) });

        Assert.Equal(CbtTextVersions.MaxVersions + 2, Db.Query("SELECT COUNT(*) FROM CbtTextVersions", r => r.GetInt64(0)).Single());   // no synced delete
        var shown = CbtTextVersions.Of(item);
        Assert.Equal(CbtTextVersions.MaxVersions, shown.Count);
        Assert.Equal("v" + (CbtTextVersions.MaxVersions + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), shown[0].Body);
    }

    [Fact]
    public void Tags_and_test_links_are_saved_and_found()
    {
        using var db = TestDatabase.Create();
        var item = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Pre-reading", Body: "x"));

        CbtTags.Set(item, CbtTags.ParseInput("CT,  dosimetry , ct"));
        var tags = CbtTags.All();
        Assert.Equal(2, tags[item].Count);
        Assert.Equal(["CT", "dosimetry"], CbtTags.Names(tags));

        Assert.True(CbtTestLinks.Set(item, [new CbtTestChoice("t-hvl", "Half-value layer", "Annual CT")]));
        Assert.False(CbtTestLinks.Set(item, [new CbtTestChoice("T-HVL", "Half-value layer", "Annual CT")]));
        Assert.Equal(item, Assert.Single(CbtTestLinks.ForTest("t-hvl", null)).Id);
        Assert.Equal(item, Assert.Single(CbtTestLinks.ForTest("other-id", "half-value layer")).Id);   // the same test in another suite
        Assert.Empty(CbtTestLinks.ForTest("other-id", "kVp accuracy"));

        CbtLibrary.Delete(item);
        Assert.Empty(CbtTestLinks.All());
        Assert.False(CbtTags.All().ContainsKey(item));
    }

    // ------------------------------------------------------------------ section PDF

    [Fact]
    public void A_section_prints_with_its_sections_blocks_and_addenda_in_order()
    {
        var all = new List<CbtNode>
        {
            new(1, CbtLibraries.Physics, null, CbtKinds.Section, "CT"),
            new(2, CbtLibraries.Physics, 1, CbtKinds.Text, "Intro", Body: "# Heading\n- one\n- two", SortOrder: 1),
            new(3, CbtLibraries.Physics, 1, CbtKinds.Section, "Artifacts", SortOrder: 2),
            new(4, CbtLibraries.Physics, 3, CbtKinds.Video, "Ring video", Url: "https://example.org/v", Chapters: "0:00 Start"),
            new(5, CbtLibraries.Physics, 2, CbtKinds.Link, "Further reading", Url: "https://example.org/r"),
        };

        var entries = CbtSectionPdf.Entries(all, CbtLibraries.Physics, 1);

        Assert.Equal(["CT", "Intro", "Further reading", "Artifacts", "Ring video"], entries.Select(e => e.Title));
        Assert.True(entries[0].IsHeading);
        Assert.Equal(3, entries[1].Text.Count);
        Assert.StartsWith("Addendum", entries[2].KindLabel);
        Assert.Contains("0:00  Start", entries[4].Lines);

        var pdf = CbtSectionPdf.GeneratePdf("CT", "Physics › CT", entries, new DateTime(2026, 12, 11, 9, 0, 0));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    // ------------------------------------------------------------------ the page

    [AvaloniaFact]
    public void The_page_saves_notes_and_tags_filter_and_preview_results()
    {
        using var db = TestDatabase.Create();
        var admin = TestUsers.AddAccount("cbt-ideas-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        try
        {
            CbtViewModel.ResetLastLocation();
            var first = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Beam hardening", Body: "Cupping in water phantoms"));
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Text, "Ring artifacts", Body: "Detector gain"));
            CbtTags.Set(first, ["CT"]);

            using var page = new CbtViewModel();
            page.Navigate(CbtLibraries.Physics, null);
            page.IsCards = false;
            var item = page.Items.Single(i => i.Id == first);
            Assert.Equal(["CT"], item.Tags);
            Assert.NotNull(page.Filters.Chip(CbtViewModel.TagsChip));

            page.ToggleSavedCommand.Execute(item);
            Assert.True(item.IsSaved);
            Assert.Equal([first], CbtSaved.SavedBy(admin.UserId!.Value));

            item.NoteDraft = "check the phantom";
            page.SaveNoteCommand.Execute(item);
            Assert.Equal("check the phantom", item.Note);

            page.Filters.SearchText = "phantom";
            page.Filters.CommitSearch();
            Assert.True(page.IsSearching);
            Assert.Single(page.SearchResults);
            Assert.Equal(first, page.SelectedResult?.NodeId);                             // previews are on: the first result shows
            Assert.Equal(first, page.PreviewItem?.Id);
            Assert.True(page.StepResult(1));                                             // one result: Down stays on it
            Assert.Equal(first, page.SelectedResult?.NodeId);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
