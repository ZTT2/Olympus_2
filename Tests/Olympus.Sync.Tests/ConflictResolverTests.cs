using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus.Sync.Tests;

/// <summary>
/// The conflict resolver as a table of cases (design OLY-19 §16.1, §8.1–§8.4; D145, D147). One expected answer per case.
/// </summary>
public sealed class ConflictResolverTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TableDef Units = SyncSchema.Find("Units")!;
    private static readonly TableDef Sessions = SyncSchema.Find("TestSessions")!;
    private static readonly TableDef Designs = SyncSchema.Find("ShieldingDesigns")!;
    private static readonly TableDef Verifications = SyncSchema.Find("ShieldingVerifications")!;
    private static readonly TableDef Audit = SyncSchema.Find("AuditLog")!;
    private static readonly TableDef QcRecords = SyncSchema.Find("QcRecords")!;
    private static readonly TableDef SuiteVersions = SyncSchema.Find("TestSuiteVersions")!;

    // ------------------------------------------------------------------ helpers

    private static JsonObject Payload(TableDef table, object row, JsonObject? children = null) =>
        SyncPayload.Compose(table, JsonSerializerNode(row), children);

    private static JsonObject JsonSerializerNode(object row) => (JsonObject)System.Text.Json.JsonSerializer.SerializeToNode(row)!;

    private static StoredRecord Stored(TableDef table, object row, long seq = 10, DateTimeOffset? at = null, bool deleted = false, JsonObject? children = null)
    {
        var p = Payload(table, row, children);
        return new StoredRecord(seq, deleted, at ?? T0, p, SyncPayload.Hash(p));
    }

    private static IncomingRecord Incoming(TableDef table, object row, long? baseSeq = 10, DateTimeOffset? at = null, bool insertOnly = false, JsonObject? children = null)
    {
        var p = Payload(table, row, children);
        return new IncomingRecord(baseSeq, at ?? T0.AddMinutes(1), p, SyncPayload.Hash(p), insertOnly);
    }

    private static string Answer(Resolution r) =>
        r.Status + (r.Reason is null ? "" : " " + r.Reason) + (r.Unchanged ? " unchanged" : "") + (r.Restores ? " restores" : "") + (r.Overwrites ? " overwrites" : "");

    private static object Draft(string notes = "a", long version = 1) => new { Status = "Draft", Notes = notes, Version = version };
    private static object Signed(string notes = "a", long version = 1) => new { Status = "Complete", Notes = notes, Version = version, SignedDate = "2026-12-01" };
    private static object Design(string status, string notes = "a", long version = 1, string modified = "m1") =>
        new { Status = status, Notes = notes, Version = version, ModifiedDate = modified };

    // ------------------------------------------------------------------ §8.1 editable records

    [Fact]
    public void A_new_record_is_accepted() =>
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "1" }, baseSeq: null), null)));

    [Fact]
    public void A_fast_forward_edit_is_accepted_without_a_conflict() =>
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, baseSeq: 10, at: T0.AddMinutes(-60)), Stored(Units, new { Room = "1" }))));

    [Fact]
    public void An_identical_payload_keeps_the_current_version() =>
        Assert.Equal("accepted unchanged", Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "1" }, baseSeq: 3), Stored(Units, new { Room = "1" }))));

    [Fact]
    public void The_later_change_wins_a_conflict() =>
        Assert.Equal("accepted overwrites",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, baseSeq: 9, at: T0.AddSeconds(1)), Stored(Units, new { Room = "1" }))));

    [Fact]
    public void The_earlier_change_loses_a_conflict() =>
        Assert.Equal("lost",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, baseSeq: 9, at: T0.AddMilliseconds(-1)), Stored(Units, new { Room = "1" }))));

    [Fact]
    public void A_tie_goes_to_the_incoming_change() =>
        Assert.Equal("accepted overwrites",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, baseSeq: 9, at: T0.AddTicks(5000)), Stored(Units, new { Room = "1" }))));

    [Fact]
    public void An_insert_the_server_never_accepted_over_an_existing_Uid_is_a_conflict() =>
        Assert.Equal("lost",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, baseSeq: null, at: T0.AddMinutes(-1)), Stored(Units, new { Room = "1" }))));

    [Theory]
    [InlineData(4, 4)]       // within five minutes ahead: kept
    [InlineData(6, 0)]       // more than five minutes ahead: the server's time
    [InlineData(-30, -30)]
    public void Change_times_are_clamped_to_the_server_clock_plus_five_minutes(int minutesAhead, int expectedMinutes)
    {
        var at = T0.AddMinutes(minutesAhead).AddTicks(1234);
        Assert.Equal(T0.AddMinutes(expectedMinutes), ConflictResolver.ClampChangedAt(at, T0));
    }

    [Fact]
    public void Change_times_are_compared_in_whole_milliseconds_UTC()
    {
        var local = new DateTimeOffset(2026, 12, 1, 3, 0, 0, 123, TimeSpan.FromHours(-9)).AddTicks(9999);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 0, 0, 123, TimeSpan.Zero), ConflictResolver.Milliseconds(local));
    }

    // ------------------------------------------------------------------ insert-only and restore

    [Fact]
    public void An_insert_only_change_never_overwrites_a_live_or_deleted_record()
    {
        Assert.Equal("skipped already present",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, insertOnly: true), Stored(Units, new { Room = "1" }))));
        Assert.Equal("skipped already present",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, insertOnly: true), Stored(Units, new { Room = "1" }, deleted: true))));
    }

    [Fact]
    public void An_edit_of_a_deleted_record_restores_it_even_with_an_identical_payload()
    {
        Assert.Equal("accepted restores",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "1" }, baseSeq: 3), Stored(Units, new { Room = "1" }, deleted: true))));
        Assert.Equal("accepted restores overwrites",
            Answer(ConflictResolver.ResolveUpsert(Units, Incoming(Units, new { Room = "2" }, baseSeq: 3), Stored(Units, new { Room = "1" }, deleted: true))));
    }

    [Fact]
    public void A_draft_edit_of_a_deleted_Approved_design_restores_the_Approved_design_and_loses_to_it() =>
        Assert.Equal("lost restores",
            Answer(ConflictResolver.ResolveUpsert(Designs, Incoming(Designs, Design("Draft", "b"), baseSeq: 3), Stored(Designs, Design("Approved"), deleted: true))));

    // ------------------------------------------------------------------ §8.2 locked records: test sessions

    [Theory]
    [InlineData("draft", "draft", 10, "accepted")]                      // draft against draft, fast-forward
    [InlineData("draft", "draft", 9, "accepted overwrites")]            // draft against draft, conflict: last write wins
    [InlineData("draft", "signed", 10, "lost")]                         // a draft never replaces a signed record
    [InlineData("signed", "draft", 9, "accepted")]                      // signed beats draft
    [InlineData("signed", "signed", 9, "rejected signed conflict")]     // two installations signed the same draft
    [InlineData("signed", "signed", 10, "rejected amendment conflict")] // an edit of the signed version without amending
    [InlineData("amend", "signed", 10, "accepted")]                     // Version 2 on the latest version
    [InlineData("amend", "signed", 9, "rejected amendment conflict")]   // Version 2 on a stale BaseSeq
    [InlineData("signed", "amended", 10, "rejected amendment conflict")]// Version 1 after Version 2 was accepted
    [InlineData("amend", "amended", 10, "rejected amendment conflict")] // two amendments of Version 1
    public void Test_sessions_follow_the_locked_record_table(string incoming, string stored, long baseSeq, string expected)
    {
        object Row(string kind, string notes) => kind switch
        {
            "draft" => Draft(notes),
            "signed" => Signed(notes),
            "amend" or "amended" => Signed(notes, 2),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var r = ConflictResolver.ResolveUpsert(Sessions, Incoming(Sessions, Row(incoming, "new"), baseSeq), Stored(Sessions, Row(stored, "old")));
        Assert.Equal(expected, Answer(r));
    }

    // ------------------------------------------------------------------ §8.2 locked records: shielding designs (D145, D147)

    [Theory]
    [InlineData("Draft", "Draft", 10, 1, "accepted")]                        // draft against draft, fast-forward
    [InlineData("Draft", "Draft", 9, 1, "accepted overwrites")]              // draft against draft, conflict: last write wins
    [InlineData("Draft", "Approved", 9, 1, "lost")]                          // a draft edit never replaces an Approved design
    [InlineData("Approved", "Draft", 9, 1, "accepted")]                      // Approved beats draft
    [InlineData("Approved", "Approved", 9, 1, "rejected signed conflict")]   // two installations approved the same draft offline
    [InlineData("Approved", "Approved", 10, 2, "accepted")]                  // D147 (user): an amendment on the latest version is accepted
    [InlineData("Approved", "Approved", 9, 2, "rejected amendment conflict")]
    public void Shielding_designs_follow_the_locked_record_table(string incoming, string stored, long baseSeq, long incomingVersion, string expected)
    {
        var r = ConflictResolver.ResolveUpsert(Designs, Incoming(Designs, Design(incoming, "new", incomingVersion), baseSeq),
            Stored(Designs, Design(stored, "old")));
        Assert.Equal(expected, Answer(r));
    }

    [Fact]
    public void An_Archived_design_is_locked_like_an_Approved_one()
    {
        Assert.True(ConflictResolver.IsLocked(Designs, Payload(Designs, Design("Archived"))));
        Assert.Equal("lost", Answer(ConflictResolver.ResolveUpsert(Designs, Incoming(Designs, Design("Draft", "b"), baseSeq: 9), Stored(Designs, Design("Archived")))));
    }

    [Theory]
    [InlineData("Archived", 10, "accepted")]               // archive an Approved design
    [InlineData("Draft", 10, "accepted")]                  // take it back to Draft
    [InlineData("Draft", 9, "accepted overwrites")]        // the same on a stale BaseSeq: last write wins
    public void Archiving_or_reopening_an_Approved_design_changes_only_its_lifecycle(string status, long baseSeq, string expected)
    {
        var r = ConflictResolver.ResolveUpsert(Designs, Incoming(Designs, Design(status, modified: "m2"), baseSeq), Stored(Designs, Design("Approved")));
        Assert.Equal(expected, Answer(r));
    }

    [Fact]
    public void Barriers_travel_with_their_design_and_an_Approved_design_with_other_barriers_is_a_signed_conflict()
    {
        var a = new JsonObject { ["ShieldingBarriers"] = new JsonArray(new JsonObject { ["Name"] = "Wall A" }) };
        var b = new JsonObject { ["ShieldingBarriers"] = new JsonArray(new JsonObject { ["Name"] = "Wall B" }) };
        var r = ConflictResolver.ResolveUpsert(Designs, Incoming(Designs, Design("Approved"), baseSeq: 9, children: b), Stored(Designs, Design("Approved"), children: a));
        Assert.Equal("rejected signed conflict", Answer(r));
        // A lifecycle change with different barriers is not a lifecycle change.
        r = ConflictResolver.ResolveUpsert(Designs, Incoming(Designs, Design("Archived"), baseSeq: 10, children: b), Stored(Designs, Design("Approved"), children: a));
        Assert.Equal("rejected amendment conflict", Answer(r));
    }

    [Fact]
    public void Shielding_verifications_lock_on_Signed()
    {
        var signed = new { Status = "Signed", Version = 1, Notes = "a" };
        Assert.Equal("lost",
            Answer(ConflictResolver.ResolveUpsert(Verifications, Incoming(Verifications, new { Status = "Complete", Version = 1, Notes = "b" }, 10), Stored(Verifications, signed))));
    }

    // ------------------------------------------------------------------ §8.3 append-only

    [Fact]
    public void An_append_only_record_is_never_changed()
    {
        Assert.Equal("rejected append only",
            Answer(ConflictResolver.ResolveUpsert(Audit, Incoming(Audit, new { Action = "B" }, baseSeq: 10), Stored(Audit, new { Action = "A" }))));
        Assert.Equal("accepted unchanged",
            Answer(ConflictResolver.ResolveUpsert(Audit, Incoming(Audit, new { Action = "A" }, baseSeq: null), Stored(Audit, new { Action = "A" }))));
    }

    [Fact]
    public void A_seed_the_server_already_holds_differently_is_a_seed_conflict_and_the_first_copy_wins() =>
        Assert.Equal("rejected seed conflict",
            Answer(ConflictResolver.ResolveUpsert(SuiteVersions, Incoming(SuiteVersions, new { State = "Published", Definition = "b" }, baseSeq: null),
                Stored(SuiteVersions, new { State = "Published", Definition = "a" }))));

    [Fact]
    public void A_draft_suite_version_is_edited_like_an_editable_record() =>
        Assert.Equal("accepted overwrites",
            Answer(ConflictResolver.ResolveUpsert(SuiteVersions, Incoming(SuiteVersions, new { State = "Draft", Definition = "b" }, baseSeq: 9),
                Stored(SuiteVersions, new { State = "Draft", Definition = "a" }))));

    [Fact]
    public void Retiring_a_published_suite_version_changes_only_its_lifecycle()
    {
        var published = new { State = "Published", Definition = "a", RetiredDate = (string?)null, ModifiedDate = "m1" };
        var retired = new { State = "Retired", Definition = "a", RetiredDate = "2026-12-01", ModifiedDate = "m2" };
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveUpsert(SuiteVersions, Incoming(SuiteVersions, retired, baseSeq: 10), Stored(SuiteVersions, published))));
        var edited = new { State = "Retired", Definition = "b", RetiredDate = "2026-12-01", ModifiedDate = "m2" };
        Assert.Equal("rejected append only", Answer(ConflictResolver.ResolveUpsert(SuiteVersions, Incoming(SuiteVersions, edited, baseSeq: 10), Stored(SuiteVersions, published))));
    }

    // ------------------------------------------------------------------ §8.4 delete groups

    private static DeleteMember Member(TableDef table, object row, long? baseSeq = 10, long seq = 10, bool deleted = false, bool stored = true) =>
        new(table, Guid.NewGuid().ToString("N"), baseSeq, stored ? Stored(table, row, seq, deleted: deleted) : null);

    [Fact]
    public void A_delete_group_unchanged_since_the_installation_saw_it_is_accepted() =>
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }), Member(Sessions, Draft())], [])));

    [Fact]
    public void A_delete_group_with_a_changed_member_is_a_stale_delete() =>
        Assert.Equal("rejected stale delete", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }), Member(Sessions, Draft(), baseSeq: 9)], [])));

    [Fact]
    public void A_delete_group_that_misses_a_live_descendant_is_a_stale_delete() =>
        Assert.Equal("rejected stale delete", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { })], [Member(Sessions, Draft())])));

    [Fact]
    public void A_delete_group_with_a_signed_member_or_signed_unmarked_descendant_is_a_signed_delete()
    {
        Assert.Equal("rejected signed delete", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }), Member(Sessions, Signed())], [])));
        Assert.Equal("rejected signed delete", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { })], [Member(Sessions, Signed())])));
        Assert.Equal("rejected signed delete",
            Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { })], [Member(Verifications, new { Status = "Signed", Version = 1 })])));
    }

    [Fact]
    public void An_Approved_shielding_design_may_be_deleted() =>   // D147 (user): only sessions and verifications refuse
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }), Member(Designs, Design("Approved"))], [])));

    [Fact]
    public void Append_only_records_go_only_with_their_parent()
    {
        Assert.Equal("rejected append only", Answer(ConflictResolver.ResolveDeleteGroup([Member(Audit, new { Action = "A" })], [])));
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }), Member(QcRecords, new { Status = "Pass" })], [])));
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveDeleteGroup([Member(SuiteVersions, new { State = "Draft" })], [])));
    }

    [Fact]
    public void A_closed_incident_and_a_disposed_waste_container_are_locked_but_an_incident_may_be_reopened()   // B3.16, B3.18
    {
        var incidents = SyncSchema.Find("RadiationIncidents")!;
        var decay = SyncSchema.Find("DecayStorageItems")!;
        var open = new { Summary = "a", ClosedDate = (string?)null, ClosedBy = (string?)null };
        var closed = new { Summary = "a", ClosedDate = "2026-12-01", ClosedBy = "Rita" };
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveUpsert(incidents, Incoming(incidents, new { Summary = "b", ClosedDate = (string?)null, ClosedBy = (string?)null }),
            Stored(incidents, open))));                                                                    // open: edited as usual
        Assert.Equal("rejected append only", Answer(ConflictResolver.ResolveUpsert(incidents,
            Incoming(incidents, new { Summary = "b", ClosedDate = "2026-12-01", ClosedBy = "Rita" }), Stored(incidents, closed))));   // closed: no edit
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveUpsert(incidents, Incoming(incidents, open), Stored(incidents, closed))));   // the reopen
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveDeleteGroup([Member(incidents, open)], [])));
        Assert.Equal("rejected signed delete", Answer(ConflictResolver.ResolveDeleteGroup([Member(incidents, closed)], [])));

        var disposed = new { Label = "Bag 7", DisposedDate = "2026-12-01" };
        Assert.Equal("rejected append only",
            Answer(ConflictResolver.ResolveUpsert(decay, Incoming(decay, new { Label = "Bag 8", DisposedDate = "2026-12-01" }), Stored(decay, disposed))));
        Assert.Equal("rejected signed delete", Answer(ConflictResolver.ResolveDeleteGroup([Member(decay, disposed)], [])));
        Assert.Equal("accepted", Answer(ConflictResolver.ResolveDeleteGroup([Member(decay, new { Label = "Bag 7", DisposedDate = (string?)null })], [])));
    }

    [Fact]
    public void Members_the_server_never_held_or_already_deleted_change_nothing()
    {
        Assert.Equal("accepted unchanged", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }, stored: false)], [])));
        Assert.Equal("accepted unchanged", Answer(ConflictResolver.ResolveDeleteGroup([Member(Units, new { }, deleted: true, baseSeq: 3)], [])));
    }

    // ------------------------------------------------------------------ payload form

    [Fact]
    public void An_aggregate_without_children_has_one_form_and_one_hash()
    {
        var none = SyncPayload.Compose(Designs, new JsonObject { ["Name"] = "R1" }, null);
        var empty = SyncPayload.Compose(Designs, new JsonObject { ["Name"] = "R1" }, new JsonObject { ["ShieldingBarriers"] = new JsonArray() });
        Assert.Equal(SyncPayload.Hash(none), SyncPayload.Hash(empty));
        Assert.NotNull(SyncPayload.Children(none)!["ShieldingBarriers"]);
        Assert.Null(SyncPayload.Children(SyncPayload.Compose(Units, new JsonObject(), null)));
    }

    [Fact]
    public void A_partial_push_keeps_the_root_columns_it_leaves_out_and_children_it_does_not_send()
    {
        var children = new JsonObject { ["ShieldingBarriers"] = new JsonArray(new JsonObject { ["Name"] = "Wall A" }) };
        var stored = SyncPayload.Compose(Designs, new JsonObject { ["Name"] = "R1", ["Notes"] = "x" }, children);
        var merged = SyncPayload.Merge(Designs, stored, new JsonObject { ["Notes"] = null }, null);
        Assert.Equal("R1", SyncPayload.Row(merged)["Name"]!.GetValue<string>());
        Assert.Null(SyncPayload.Row(merged)["Notes"]);
        Assert.Single(SyncPayload.Children(merged)!["ShieldingBarriers"]!.AsArray());
        var cleared = SyncPayload.Merge(Designs, stored, new JsonObject(), new JsonObject { ["ShieldingBarriers"] = new JsonArray() });
        Assert.Empty(SyncPayload.Children(cleared)!["ShieldingBarriers"]!.AsArray());

        // A child table at a time: a change that sends the units only does not clear the notifications.
        var reports = SyncSchema.Find("DoseReports")!;
        var both = SyncPayload.Compose(reports, new JsonObject(), new JsonObject { ["DoseReportUnits"] = new JsonArray(new JsonObject()), ["DoseReportNotifications"] = new JsonArray(new JsonObject()) });
        var units = SyncPayload.Merge(reports, both, new JsonObject(), new JsonObject { ["DoseReportUnits"] = new JsonArray() });
        Assert.Empty(SyncPayload.Children(units)!["DoseReportUnits"]!.AsArray());
        Assert.Single(SyncPayload.Children(units)!["DoseReportNotifications"]!.AsArray());
    }

    [Theory]
    [InlineData("SignedDate IS NOT NULL", """{"SignedDate":null}""", false)]
    [InlineData("SignedDate IS NOT NULL", """{}""", false)]
    [InlineData("SignedDate IS NOT NULL", """{"SignedDate":"2026"}""", true)]
    [InlineData("State <> 'Draft'", """{"State":null}""", false)]        // NULL is neither equal nor unequal
    [InlineData("State <> 'Draft'", """{"State":"Retired"}""", true)]
    [InlineData("Status IN ('Approved', 'Archived')", """{"Status":"Archived"}""", true)]
    [InlineData("Status IN ('Approved', 'Archived')", """{"Status":"approved"}""", false)]  // case-sensitive, as SQLite's =
    [InlineData("1 = 1", """{}""", true)]
    [InlineData("1 = 0", """{}""", false)]
    [InlineData("Kind = 'Test' AND (A IS NULL OR B = 'x')", """{"Kind":"Test","A":1,"B":"x"}""", true)]
    [InlineData("Version = '2'", """{"Version":2}""", true)]
    public void Row_predicates_follow_SQL(string predicate, string row, bool expected) =>
        Assert.Equal(expected, RowPredicate.Parse(predicate).Matches(JsonNode.Parse(row)!.AsObject()));

    [Fact]
    public void A_link_term_asks_whether_the_linked_record_is_visible()
    {
        var p = RowPredicate.Parse("TestSessionID IS NULL OR TestSessionID>TestSessions");
        var row = JsonNode.Parse("""{"TestSessionID":{"uid":"s1"}}""")!.AsObject();
        Assert.True(p.Matches(row, (t, uid) => t == "TestSessions" && uid == "s1"));
        Assert.False(p.Matches(row, (_, _) => false));
        Assert.Equal(("TestSessionID", "TestSessions"), Assert.Single(p.LinkTerms));
    }

    [Theory]
    [InlineData("Status = Approved")]
    [InlineData("Status IN ()")]
    [InlineData("ImageSeriesID IN (SELECT ID FROM ImageSeries)")]
    [InlineData("A = 'x' OR")]
    public void Anything_outside_the_small_language_is_refused(string predicate) =>
        Assert.Throws<FormatException>(() => RowPredicate.Parse(predicate));
}
