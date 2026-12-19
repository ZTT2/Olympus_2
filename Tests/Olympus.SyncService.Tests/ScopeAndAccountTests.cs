using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// What each account may push and pull (design §10.2, §16.3): client scope and row filters, visibility that follows a
/// linked record, scope resets (§6.5), files by scope, accounts kept in step with synced Users records (§10.3, D147), the
/// encryption refusal (rev. 2 §4.2) and the access log.
/// </summary>
public sealed class ScopeAndAccountTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static string Status(ChangeResult r) => r.Status + (r.Reason is null ? "" : " " + r.Reason);

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        return admin;
    }

    private async Task<(SyncDriver Driver, string UserUid)> AccountAsync(SyncDriver admin, string name, string level, params string[] sites)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(uid, name, level, sites))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private async Task<JsonElement> HelloAsync(SyncDriver driver)
    {
        var response = await _s.GetAsync("/sync/hello", driver.Session);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    // ------------------------------------------------------------------ client scope and filters

    [Fact]
    public async Task A_client_pulls_only_its_sites_records_that_its_filters_let_through()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, unitA, unitB) = (NewUid(), NewUid(), NewUid(), NewUid());
        var (draft, complete, completeB, approved, draftDesign, check, model, seriesFree, seriesDraft) =
            (NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "A"), Site(siteB, "B"), Unit(unitA, siteA, "SN-A"), Unit(unitB, siteB, "SN-B"),
            TestSession(draft, unitA), TestSession(complete, unitA, "Complete"), TestSession(completeB, unitB, "Complete"),
            Design(approved, unitA, "Approved"), Design(draftDesign, unitA, "Draft"),
            Up("QcChecks", check, Row(("UnitID", Link(unitA)), ("Name", "Noise"))),
            Up("ReferenceUnitModels", model, Row(("Make", "Acme"), ("Model", "X1"), ("Modality", "CT"))),
            Up("ImageSeries", seriesFree, Row(("UnitID", Link(unitA)), ("Kind", "Test"))),
            Up("ImageSeries", seriesDraft, Row(("UnitID", Link(unitA)), ("Kind", "Test"), ("TestSessionID", Link(draft)))));
        var (client, clientUid) = await AccountAsync(admin, "cli", AccessLevel.Client, siteA);

        var pulled = await client.PullAllAsync();
        var upserts = pulled.Where(c => c.Op == SyncOp.Upsert).Select(c => c.Uid).ToHashSet();
        Assert.Equal(new[] { siteA, unitA, complete, approved, check, model, seriesFree, clientUid }.ToHashSet(), upserts);   // QcChecks: a site technologist's Daily QC (D305)
        // A record of its scope that it may not see arrives only as a delete; nothing outside its scope arrives at all.
        var deletes = pulled.Where(c => c.Op == SyncOp.Delete).Select(c => c.Uid).ToHashSet();
        Assert.Subset(new[] { draft, draftDesign, seriesDraft }.ToHashSet(), deletes);
        Assert.DoesNotContain(pulled, c => c.Uid == siteB || c.Uid == unitB || c.Uid == completeB);
        Assert.DoesNotContain(pulled, c => c.Table == "Users" && c.Uid != clientUid);
        var cursor = pulled.Max(c => c.Seq);

        // The draft session is completed: the session and the series linked to it become visible together.
        var d = _s.Get<IRowStore>().Find(draft)!;
        await admin.PushOneAsync(TestSession(draft, unitA, "Complete", baseSeq: d.Seq, at: Clock.At(1)));
        var next = await client.PullAllAsync(cursor);
        Assert.Contains(next, c => c.Uid == draft && c.Op == SyncOp.Upsert);
        Assert.Contains(next, c => c.Uid == seriesDraft && c.Op == SyncOp.Upsert);
        cursor = next.Max(c => c.Seq);

        // A complete session taken back to draft leaves the client's copy.
        var c1 = _s.Get<IRowStore>().Find(complete)!;
        await admin.PushOneAsync(TestSession(complete, unitA, "Draft", baseSeq: c1.Seq, at: Clock.At(2)));
        Assert.Contains(await client.PullAllAsync(cursor), c => c.Uid == complete && c.Op == SyncOp.Delete);
    }

    [Fact]
    public async Task A_client_pulls_its_planned_visits_and_told_follow_ups_without_the_hidden_fields()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, unitA, unitB, session, draft) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "A"), Site(siteB, "B"), Unit(unitA, siteA, "SN-A"), Unit(unitB, siteB, "SN-B"),
            TestSession(session, unitA, "Complete"), TestSession(draft, unitA));

        static PushChange Task(string uid, JsonObject where, int scheduled = 1, int completed = 0, JsonObject? children = null)
        {
            var row = Row(("Name", "Swap the CT tube"), ("Notes", "Bring the spare"), ("StartAt", "2027-01-05 09:00"), ("EndAt", "2027-01-05 12:00"),
                ("IsScheduled", scheduled), ("IsCompleted", completed), ("CreatedAt", "2026-12-01"));
            foreach (var (k, v) in where) row[k] = v?.DeepClone();
            return Up("CalendarTasks", uid, row, children: children);
        }

        static PushChange Issue(string uid, string sessionUid, string? notified) =>
            Up("TestIssues", uid, Row(("SessionID", Link(sessionUid)), ("TestID", "T1"), ("TestName", "Noise"), ("Severity", "Major"),
                ("NotifiedDate", notified), ("Responsible", "Service engineer"), ("OpenedDate", "2026-11-30"), ("Resolution", "Pending parts")));

        var (byUnit, bySite, otherSite, done, unscheduled) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        var (told, untold, fromDraft) = (NewUid(), NewUid(), NewUid());
        var attachments = new JsonObject
        {
            ["CalendarTaskAttachments"] = new JsonArray(Row(("FileName", "quote.pdf"), ("ContentType", "application/pdf"), ("AddedAt", "2026-12-01")))
        };
        await admin.PushAsync(Task(byUnit, Row(("UnitID", Link(unitA))), children: attachments), Task(bySite, Row(("SiteID", Link(siteA)))),
            Task(otherSite, Row(("UnitID", Link(unitB)))), Task(done, Row(("UnitID", Link(unitA))), completed: 1),
            Task(unscheduled, Row(("SiteID", Link(siteA))), scheduled: 0),
            Issue(told, session, "2026-12-01"), Issue(untold, session, null), Issue(fromDraft, draft, "2026-12-01"));
        var (client, _) = await AccountAsync(admin, "cli", AccessLevel.Client, siteA);

        var pulled = await client.PullAllAsync();
        var upserts = pulled.Where(c => c.Op == SyncOp.Upsert).ToDictionary(c => c.Uid);
        Assert.True(upserts.ContainsKey(byUnit) && upserts.ContainsKey(bySite) && upserts.ContainsKey(told));
        foreach (var hidden in new[] { otherSite, done, unscheduled, untold, fromDraft }) Assert.False(upserts.ContainsKey(hidden));
        Assert.DoesNotContain(pulled, c => c.Uid == otherSite);                                 // outside its scope: nothing at all

        var visit = upserts[byUnit];
        Assert.Equal("2027-01-05 09:00", visit.Row!["StartAt"]!.GetValue<string>());
        Assert.Equal(unitA, visit.Row["UnitID"]!["uid"]!.GetValue<string>());
        foreach (var column in new[] { "Name", "Notes", "AssignedUserID", "CreatedByUserID" }) Assert.False(visit.Row.ContainsKey(column), column);
        Assert.False(visit.Children?.ContainsKey("CalendarTaskAttachments") ?? false);

        var followUp = upserts[told].Row!;
        Assert.Equal("Major", followUp["Severity"]!.GetValue<string>());
        Assert.False(followUp.ContainsKey("Responsible"));
        Assert.False(followUp.ContainsKey("Resolution"));

        // Staff pull the same records whole.
        var staff = (await admin.PullAllAsync()).Where(c => c.Op == SyncOp.Upsert).ToDictionary(c => c.Uid);
        Assert.Equal("Swap the CT tube", staff[byUnit].Row!["Name"]!.GetValue<string>());
        Assert.Single(staff[byUnit].Children!["CalendarTaskAttachments"]!.AsArray());
        Assert.Equal("Pending parts", staff[told].Row!["Resolution"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_client_pushes_only_its_own_profile_and_presets()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        await admin.PushOneAsync(Site(site, "A"));
        var (client, clientUid) = await AccountAsync(admin, "cli", AccessLevel.Client, site);
        var adminUid = _s.Get<AccountStore>().FindByUsername("admin")!.UserUid!;

        Assert.Equal("rejected forbidden", Status(await client.PushOneAsync(Site(NewUid(), "Mine"))));
        Assert.Equal(ChangeStatus.Accepted,
            (await client.PushOneAsync(Up("WindowLevelPresets", NewUid(), Row(("UserID", Link(clientUid)), ("Name", "Soft"))))).Status);
        Assert.Equal("rejected forbidden",
            Status(await client.PushOneAsync(Up("WindowLevelPresets", NewUid(), Row(("UserID", Link(adminUid)), ("Name", "Soft"))))));

        var own = _s.Get<IRowStore>().Find(clientUid)!;
        Assert.Equal(ChangeStatus.Accepted, (await client.PushOneAsync(Up("Users", clientUid, Row(("City", "Nome")), own.Seq))).Status);
        own = _s.Get<IRowStore>().Find(clientUid)!;
        Assert.Equal("rejected forbidden", Status(await client.PushOneAsync(Up("Users", clientUid, Row(("AccessLevel", "Administrator")), own.Seq))));
        Assert.Equal("rejected forbidden", Status(await client.PushOneAsync(Up("Users", clientUid, Row(("City", "x")), own.Seq,
            children: new JsonObject { ["ClientSites"] = new JsonArray(), ["UserReleasePins"] = new JsonArray(), ["UserReleaseNotices"] = new JsonArray() }))));
    }

    [Fact]
    public async Task A_physicist_edits_only_its_own_account_and_never_its_access_level()
    {
        var admin = await AdminAsync();
        var (pat, patUid) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var adminUid = _s.Get<AccountStore>().FindByUsername("admin")!.UserUid!;
        Assert.Equal("rejected forbidden", Status(await pat.PushOneAsync(User(NewUid(), "newbie", AccessLevel.Physicist))));
        Assert.Equal("rejected forbidden", Status(await pat.PushOneAsync(Up("Users", adminUid, Row(("City", "x")), _s.Get<IRowStore>().Find(adminUid)!.Seq))));
        var own = _s.Get<IRowStore>().Find(patUid)!;
        Assert.Equal("rejected forbidden", Status(await pat.PushOneAsync(Up("Users", patUid, Row(("Username", "patrick")), own.Seq))));
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Up("Users", patUid, Row(("Title", "Dr")), own.Seq))).Status);
        Assert.Equal("rejected forbidden", Status(await pat.PushOneAsync(Del("Users", adminUid, _s.Get<IRowStore>().Find(adminUid)!.Seq))));
    }

    [Fact]
    public async Task A_client_downloads_only_files_its_records_name()
    {
        var admin = await AdminAsync();
        var (siteA, siteB) = (NewUid(), NewUid());
        var (photoA, photoB) = ("photo of site A"u8.ToArray(), "photo of site B"u8.ToArray());
        var (shaA, shaB) = (Convert.ToHexStringLower(SHA256.HashData(photoA)), Convert.ToHexStringLower(SHA256.HashData(photoB)));
        foreach (var (sha, bytes) in new[] { (shaA, photoA), (shaB, photoB) })
            Assert.True((await _s.SendAsync(HttpMethod.Put, "/files/" + sha, admin.Session, new ByteArrayContent(bytes))).IsSuccessStatusCode);
        await admin.PushAsync(Site(siteA, "A", photoSha: shaA), Site(siteB, "B", photoSha: shaB));
        var (client, _) = await AccountAsync(admin, "cli", AccessLevel.Client, siteA);

        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/files/" + shaA, client.Session)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/files/" + shaB, client.Session)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/files/" + shaB, admin.Session)).StatusCode);
    }

    [Fact]
    public async Task Changing_a_clients_sites_or_moving_a_unit_asks_the_client_to_pull_its_whole_scope()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, unit) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "A"), Site(siteB, "B"), Unit(unit, siteB, "SN-1"));
        var (client, clientUid) = await AccountAsync(admin, "cli", AccessLevel.Client, siteA);
        await client.PullAsync(0);
        Assert.False((await HelloAsync(client)).GetProperty("scopeResetRequired").GetBoolean());

        var u = _s.Get<IRowStore>().Find(unit)!;
        await admin.PushOneAsync(Unit(unit, siteA, "SN-1", baseSeq: u.Seq, at: Clock.At(1)));
        var hello = await HelloAsync(client);
        Assert.True(hello.GetProperty("scopeResetRequired").GetBoolean());
        await client.PullAsync(0);
        Assert.False((await HelloAsync(client)).GetProperty("scopeResetRequired").GetBoolean());

        var me = _s.Get<IRowStore>().Find(clientUid)!;
        await admin.PushOneAsync(User(clientUid, "cli", AccessLevel.Client, siteA, siteB) with { BaseSeq = me.Seq, ChangedAt = Clock.At(2) });
        hello = await HelloAsync(client);
        Assert.True(hello.GetProperty("scopeResetRequired").GetBoolean());
        Assert.Equal(new[] { siteA, siteB }.Order(), hello.GetProperty("assignedSiteUids").EnumerateArray().Select(e => e.GetString()!).Order());
    }

    [Fact]
    public async Task A_records_site_follows_its_unit_when_the_unit_moves()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, unit, session) = (NewUid(), NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(siteA, "A"), Site(siteB, "B"), Unit(unit, siteA, "SN-1"), TestSession(session, unit, "Complete"));
        await admin.PushOneAsync(Unit(unit, siteB, "SN-1", baseSeq: r.Results[2].Seq, at: Clock.At(1)));
        Assert.Equal(siteB, _s.Get<IRowStore>().Find(session)!.SiteUid);
    }

    // ------------------------------------------------------------------ accounts from Users records (§10.3, D147)

    [Fact]
    public async Task A_bootstrap_administrator_is_linked_to_its_Users_record_by_name()
    {
        Assert.Equal(HttpStatusCode.Created, (await _s.BootstrapAsync("Admin", ServiceFixture.Password)).StatusCode);
        var admin = new SyncDriver(_s, await _s.SignInAsync("Admin"));
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(uid, "admin", AccessLevel.Administrator))).Status);
        Assert.Equal(uid, (await HelloAsync(admin)).GetProperty("userUid").GetString());
    }

    [Fact]
    public async Task A_new_account_signs_in_only_after_an_administrators_temporary_password_is_changed()
    {
        var admin = await AdminAsync();
        var (pat, _) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var newbie = NewUid();
        await admin.PushOneAsync(User(newbie, "newbie", AccessLevel.Physicist));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("newbie", "anything at all")).StatusCode);

        const string temporary = "temporary-123";
        var url = $"/admin/accounts/{newbie}/password";
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _s.SendAsync(HttpMethod.Post, url, pat.Session, JsonContent.Create(new { newPassword = temporary }))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _s.SendAsync(HttpMethod.Post, url, admin.Session, JsonContent.Create(new { newPassword = temporary }))).StatusCode);
        var first = await _s.LoginAsync("newbie", temporary);
        Assert.Equal("password_change_required", await _s.ErrorOf(first));

        var change = await _s.Client.PostAsJsonAsync("/auth/password", new { username = "newbie", currentPassword = temporary, newPassword = ServiceFixture.Password });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        await _s.SignInAsync("newbie");
    }

    [Fact]
    public async Task Deleting_a_Users_record_signs_its_account_out_everywhere()
    {
        var admin = await AdminAsync();
        var (pat, patUid) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", pat.Session)).StatusCode);
        var answer = await admin.PushOneAsync(Del("Users", patUid, _s.Get<IRowStore>().Find(patUid)!.Seq));
        Assert.Equal(ChangeStatus.Accepted, answer.Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", pat.Session)).StatusCode);
    }

    // ------------------------------------------------------------------ encryption, hello, access log

    [Fact]
    public async Task With_the_encryption_rule_on_an_installation_that_does_not_say_its_database_is_encrypted_gets_no_device()
    {
        using var strict = new ServiceFixture(settings => settings["Sync:RequireEncryptedInstallations"] = "true");
        strict.AddAccount("pat", AccessLevel.Physicist);
        var refused = await strict.Client.PostAsJsonAsync("/auth/login", new { username = "pat", password = ServiceFixture.Password, deviceName = "PC" });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("installation_not_encrypted", await strict.ErrorOf(refused));
        Assert.Equal(HttpStatusCode.OK, (await strict.Client.PostAsJsonAsync("/auth/login",
            new { username = "pat", password = ServiceFixture.Password, deviceName = "PC", databaseEncrypted = true })).StatusCode);
    }

    [Fact]
    public async Task The_encryption_rule_is_off_by_default_so_a_browser_can_sign_in()
    {
        // The browser sign-in decision: a browser has no local database to encrypt.
        _s.AddAccount("pat", AccessLevel.Physicist);
        Assert.Equal(HttpStatusCode.OK,
            (await _s.Client.PostAsJsonAsync("/auth/login", new { username = "pat", password = ServiceFixture.Password, deviceName = "Browser" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.Client.PostAsJsonAsync("/auth/login",
            new { username = "pat", password = ServiceFixture.Password, deviceName = "Browser", databaseEncrypted = false })).StatusCode);
    }

    [Fact]
    public async Task Hello_gives_each_device_a_fixed_pull_offset_within_five_minutes()
    {
        var admin = await AdminAsync();
        var first = (await HelloAsync(admin)).GetProperty("pullOffsetSeconds").GetInt32();
        Assert.InRange(first, 0, 299);
        Assert.Equal(first, (await HelloAsync(admin)).GetProperty("pullOffsetSeconds").GetInt32());
        var offsets = Enumerable.Range(0, 200).Select(i => Endpoints.SyncEndpoints.PullOffsetSeconds("device-" + i)).Distinct().Count();
        Assert.True(offsets > 100, $"only {offsets} distinct offsets for 200 devices");
    }

    [Fact]
    public async Task Every_push_and_pull_is_logged_with_its_tables_and_count_and_no_values()
    {
        var admin = await AdminAsync();
        await admin.PushAsync(Site(NewUid(), "Secret Clinic"), Site(NewUid(), "Other"));
        await admin.PullAsync(0);
        var log = _s.Get<AccessLogStore>().Recent(10);
        var push = log.First(e => e.Path == "/sync/push" && e.RowCount == 2);
        Assert.Equal("Sites", push.Tables);
        Assert.False(push.PatientFieldsSent);
        Assert.Contains(log, e => e.Path == "/sync/pull" && e.RowCount >= 3);
        Assert.DoesNotContain(log, e => (e.Tables ?? "").Contains("Secret", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ the access matrix (§10.2, §16.3)

    public static TheoryData<string> RecordTables() => new(SyncSchema.Tables.Where(t => t.IsRecord).Select(t => t.Name));

    [Theory]
    [MemberData(nameof(RecordTables))]
    public void Every_access_level_against_every_table(string tableName)
    {
        var table = SyncSchema.Find(tableName)!;
        var me = NewUid();
        Account Level(string level) => new("acct", "name", "hash", level, false, false, me);
        var uid = NewUid();
        var row = new JsonObject();
        if (table.Owner is { } owner && owner != SyncSchema.UidColumn) row[owner] = Link(me);
        if (tableName == "ScheduledSends") row["State"] = "Queued";   // a push may only queue a send (QoL B1)
        if (tableName == "LoneWorkerCheckIns") row["State"] = "Active";   // a check-in is Active or Out (B3.02)
        var payload = SyncPayload.Compose(table, row, null);

        // A new record: administrators always; physicists anything but an account and the administrator-only settings (D297);
        // clients only a row they own.
        var staffTable = tableName != "Users" && !AdministratorTables.Tables.Contains(tableName);
        // The Messages tables (D309) are checked row by row (MessageWritesTests): staff write only in their own name, so an empty row is refused.
        // So are the training bench's sign-offs, drill results and flashcards (D318, TrainingWritesTests), always with the push's writer.
        // So are a site's visit answers and requested documents (D325, VisitAndDocumentWritesTests): staff never write in a site's name.
        // So are the past result imports (Q37, PastResultWritesTests): always in the account's own name.
        var messages = StaffMessageCheck.Covers(tableName) || TrainingWrites.Covers(tableName) || StaffSiteAnswerCheck.Covers(tableName) || SiteReportWriteCheck.Covers(tableName)   // Q76, Q48: SiteReportWritesTests
            || PlanningWriteCheck.Covers(tableName) || tableName == PastResultWriteCheck.Imports   // leave and cover (Q14, Q16): PlanningWritesTests
            || tableName == ProblemReportRules.Table   // a problem report (Q23): ProblemReportWritesTests
            || EngineerFixes.Covers(tableName)   // a service engineer's answer (Q91): ExpiringLinkAnswerTests
            || SiteGroupImageCheck.Covers(tableName)   // a site group's picture (D378): SiteGroupImageWriteTests
            || MoneyTables.Covers(tableName)   // agreements and money (QoL D3): MoneyWritesTests
            || ComplianceWriteCheck.Covers(tableName)   // compliance and people (QoL D4): ComplianceWritesTests
            || tableName == DoseExplainerPages.Table;   // a patient dose page needs its code and content (B3.09): DoseExplainerPageTests
        Assert.Equal(!messages && tableName != ReviewWrites.Table, AccessRules.CanUpsert(Level(AccessLevel.Administrator), table, uid, payload, null, null));
        // A peer review row (D306) is checked row by row (ReviewWritesTests), an administrator's too: an empty one is refused.
        Assert.Equal(staffTable && tableName != ReviewWrites.Table && !messages, AccessRules.CanUpsert(Level(AccessLevel.Physicist), table, uid, payload, null, null));
        Assert.Equal(ClientOwned(tableName), AccessRules.CanUpsert(Level(AccessLevel.Client), table, uid, payload, null, null));

        // Deletes follow the same split; nobody but an administrator deletes an account.
        Assert.True(AccessRules.CanDelete(Level(AccessLevel.Administrator), table, null));
        Assert.Equal(staffTable, AccessRules.CanDelete(Level(AccessLevel.Physicist), table, null));
        Assert.Equal(ClientOwned(tableName), AccessRules.CanDelete(Level(AccessLevel.Client), table, null));
    }

    // The tables a client account writes its own rows of: its DICOM Viewer presets and its Sim Med rows (D152).
    private static bool ClientOwned(string table) =>
        table is "WindowLevelPresets" or "SimMedScenarios" or "SimMedDrugs" or "SimMedComorbidities" or "SimMedRuns";

    [Fact]
    public void Client_accounts_pull_only_the_tables_the_Client_Report_Viewer_shows_and_the_reference_data()
    {
        // CalendarTasks and TestIssues: the Client Dashboard's planned visits and told follow-ups (ADD-014), their hidden columns stripped.
        // Conversations, Messages, MessageReads and MessageAttachments: the Messages page of the account's sites (D309). SiteFloorMaps and UnitMapMarkers: the Floor Maps tab (D310); never the room notes. SiteTestRules: the due rule beside a due date (SWS.07); never SiteAccess.
        // ResourceShares: the Documents tab, the documents shared with the account's sites (RES.14).
        // VisitAnswers and RequestedDocuments: the Client Dashboard's visit answers (BRD.17) and the documents asked in Messages (MSG.04).
        Assert.Equal(new[] { "CalendarTasks", "ClientRequests", "ClinicalProtocols", "Conversations", "DoseReports", "ImageAnnotations", "ImageSeries", "MessageAttachments", "MessageReads", "Messages", "QcChecks", "QcClosedDays", "QcHolds", "QcRecordReviews", "QcRecords", "ReportDeliveries", "RequestedDocuments", "ResourceShares", "ShieldingDesigns", "SiteContacts", "SiteFloorMaps", "SiteTestRules", "Sites",
            "TestIssues", "TestSessions", "UnitDownMarks", "UnitMapMarkers", "UnitReports", "Units", "VisitAnswers" }, ClientScopes.SiteTables.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "AppSettings", "OnCallRota", "PracticeBrand", "ReferenceComponents", "ReferenceUnitModels", "ReleaseItemTemplates", "Releases",
                "ReportSnippets", "ReportTemplateVersions", "ReportTemplates", "Resources", "SimMedComorbidities", "SimMedDrugs", "SimMedScenarios", "TestIntervals", "TestSuiteVersions", "TestSuites" }
            .Where(t => SyncSchema.Find(t) is { IsRecord: true }).Order(StringComparer.Ordinal), ClientScopes.GlobalTables.Order(StringComparer.Ordinal));
        // §10.2: never other accounts, the audit trail, task attachments or test instruments.
        foreach (var never in new[] { "AuditLog", "CalendarTaskAttachments", "TestInstruments", "Users", "ShieldingVerifications", "SiteAccess", "HealthSystems", "SiteGroupImages", "Regulations", "RegulatoryRequirements" })
            Assert.DoesNotContain(never, ClientScopes.SiteTables.Concat(ClientScopes.GlobalTables));
    }
}
