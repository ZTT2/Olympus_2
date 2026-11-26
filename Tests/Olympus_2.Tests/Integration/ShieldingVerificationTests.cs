using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Shielding verifications stored in a real database: round trip, signing and amendments, audit, cascades, migration.</summary>
public class ShieldingVerificationTests
{
    private static (int UnitId, ShieldingDesign Design) AddDesign(TestDatabase db, string serial = "SN-1", string site = "Test Hospital")
    {
        var (_, unit) = db.AddSiteAndUnit(site, serial);
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            // In Review, not Approved: an approved design can't be deleted, alone or with its unit (D127).
            UnitID = unit.id, Name = "Rad Room", Status = "In Review", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in", RequiredLeadEquivalent = 0.9 },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });
        return (unit.id!.Value, ShieldingManager.GetDesign(id)!);
    }

    private static ShieldingVerification NewVerification(int unitId, ShieldingDesign design, DateTime? date = null)
    {
        var v = new ShieldingVerification
        {
            DesignId = design.DesignID!.Value, UnitId = unitId, Date = date ?? new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            SourceInstrumentId = 4, SourceName = "Cs-137 check source", SourceNuclide = "Cs-137", SourceActivity = 10,
            SourceActivityUnit = ActivityUnits.MicroCurie, SourceReferenceDate = new DateTime(2020, 1, 1),
            MeterInstrumentId = 7, MeterName = "Fluke 451P", MeterSerialNumber = "451-22", MeterCalibrationDue = new DateTime(2027, 3, 1),
            MeterMaxReading = 50000, ReadingUnit = ReadingUnits.MicroSievertPerHour, Background = 0.1, Notes = "Before drywall",
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
        v.Points.Add(new ShieldingVerificationPoint
        {
            BarrierKey = "w1", Label = "N1", X = 1.5, Y = 2.25, SourceDistance = 0.3, DetectorDistance = 0.05, OpenDistance = 0.35,
            OpenReading = 100, ShieldedReading = 85, PointBackground = 0.2, Notes = "Seam"
        });
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "Floor", Label = "F1", OpenReading = 100, ShieldedReading = 1 });
        ShieldingVerificationCalculator.Evaluate(v, design);
        return v;
    }

    [Fact]
    public void Verifications_round_trip_with_snapshots_barriers_points_and_results()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(v);
        Assert.NotNull(v.Id);

        var loaded = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.Equal(design.DesignID, loaded.DesignId);
        Assert.Equal(unitId, loaded.UnitId);
        Assert.Equal(new DateTime(2026, 11, 7), loaded.Date);
        Assert.Equal(VerificationMethods.CheckSource, loaded.Method);
        Assert.Equal(VerificationStatuses.Draft, loaded.Status);
        Assert.Equal("Cs-137", loaded.SourceNuclide);
        Assert.Equal(0.37, loaded.SourceActivityMBq!.Value, 9);
        Assert.Equal(new DateTime(2020, 1, 1), loaded.SourceReferenceDate);
        Assert.Equal("451-22", loaded.MeterSerialNumber);
        Assert.Equal(new DateTime(2027, 3, 1), loaded.MeterCalibrationDue);
        Assert.Equal(50000, loaded.MeterMaxReading);
        Assert.Equal(ReadingUnits.MicroSievertPerHour, loaded.ReadingUnit);
        Assert.Equal(0.9, loaded.PassFraction);
        Assert.Equal(20, loaded.ReferenceTolerancePercent);
        Assert.Equal(1, loaded.Version);
        Assert.Equal(v.Result, loaded.Result);

        Assert.Equal(new[] { "w1", "Floor" }, loaded.Barriers.Select(b => b.BarrierKey));
        Assert.Equal("1/16 in", loaded.Barriers[0].SpecifiedThickness);
        Assert.Equal(0.9, loaded.Barriers[0].RequiredLeadEquivalent);
        Assert.Equal(v.Barriers[0].Result, loaded.Barriers[0].Result);

        var n1 = loaded.Points[0];
        Assert.Equal("N1", n1.Label);
        Assert.Equal(0.35, n1.OpenDistance);
        Assert.Equal(0.2, n1.PointBackground);
        Assert.Equal(v.Points[0].Transmission, n1.Transmission);
        Assert.Equal(v.Points[0].InferredLeadEquivalent, n1.InferredLeadEquivalent);
        Assert.Equal(v.Points[0].Result, n1.Result);
        Assert.Equal(1, loaded.Points[1].SortOrder);
        Assert.Equal(v.Points[1].BelowDetection, loaded.Points[1].BelowDetection);
        Assert.Single(loaded.PointsFor(loaded.Barriers[0]));

        Assert.Contains(AuditTrail.For(ShieldingVerificationManager.Entity, v.Id.Value.ToString()), e => e.Action == AuditTrail.Created);
    }

    [Fact]
    public void Saving_replaces_points_and_lists_newest_first()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var older = NewVerification(unitId, design, new DateTime(2026, 1, 5));
        var newer = NewVerification(unitId, design, new DateTime(2026, 6, 5));
        ShieldingVerificationManager.Save(older);
        ShieldingVerificationManager.Save(newer);

        newer.Points.RemoveAt(1);
        newer.Surveyor = "Second Surveyor";
        ShieldingVerificationManager.Save(newer);

        var loaded = ShieldingVerificationManager.Get(newer.Id!.Value)!;
        Assert.Single(loaded.Points);
        Assert.Equal("Second Surveyor", loaded.Surveyor);
        Assert.Equal(new[] { newer.Id, older.Id }, ShieldingVerificationManager.GetForDesign(design.DesignID!.Value).Select(x => x.Id));
        Assert.Equal(newer.Id, ShieldingVerificationManager.LatestForDesign(design.DesignID!.Value)!.Id);
        Assert.Equal(2, ShieldingVerificationManager.GetForUnit(unitId).Count);
        Assert.Contains(AuditTrail.For(ShieldingVerificationManager.Entity, newer.Id.Value.ToString()),
            e => e.Field == "Surveyor" && e.NewValue == "Second Surveyor");
    }

    [Fact]
    public void Signed_verifications_are_locked_and_changes_are_amendments()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(v);
        var id = v.Id!.Value;

        Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Sign(id, "T. Physicist", "DABR", DateTime.Today));  // still a draft

        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Sign(id, "T. Physicist", "DABR", new DateTime(2026, 11, 8));
        Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Sign(id, "Again", null, DateTime.Today));

        var signed = ShieldingVerificationManager.Get(id)!;
        Assert.True(signed.IsLocked);
        Assert.Equal(VerificationStatuses.Signed, signed.Status);
        Assert.Equal("DABR", signed.SignedCredentials);

        signed.Notes = "Corrected";
        Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Save(signed));
        Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Delete(id));

        signed.AmendmentReason = "Typo in the notes";
        ShieldingVerificationManager.Save(signed);
        var amended = ShieldingVerificationManager.Get(id)!;
        Assert.Equal(2, amended.Version);
        Assert.Equal("T. Physicist", amended.SignedBy);
        Assert.Equal(new DateTime(2026, 11, 8), amended.SignedDate);
        Assert.Equal(VerificationStatuses.Signed, amended.Status);
        Assert.Equal("Corrected", amended.Notes);

        var audit = AuditTrail.For(ShieldingVerificationManager.Entity, id.ToString());
        Assert.Contains(audit, e => e.Action == AuditTrail.Signed);
        Assert.Contains(audit, e => e.Action == AuditTrail.Amended && e.Field == "Version" && e.NewValue == "2");
        Assert.Contains(audit, e => e.Action == AuditTrail.Amended && e.Field == "Reason" && e.NewValue == "Typo in the notes");
    }

    [Fact]
    public void Unsigned_saves_cannot_claim_a_signature()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        v.Status = VerificationStatuses.Signed;
        v.SignedBy = "Someone";
        v.SignedDate = DateTime.Today;
        ShieldingVerificationManager.Save(v);

        var loaded = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.False(loaded.IsSigned);
        Assert.Null(loaded.SignedBy);
        Assert.Equal(VerificationStatuses.Complete, loaded.Status);
    }

    [Fact]
    public void Drafts_can_be_deleted_with_their_points()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Delete(v.Id!.Value);

        Assert.Null(ShieldingVerificationManager.Get(v.Id.Value));
        Assert.Equal(0, CountRows(db, "ShieldingVerificationPoints"));
        Assert.Equal(0, CountRows(db, "ShieldingVerificationBarriers"));
        Assert.Contains(AuditTrail.For(ShieldingVerificationManager.Entity, v.Id.Value.ToString()), e => e.Action == AuditTrail.Deleted);
    }

    [Fact]
    public void Deleting_a_verification_removes_its_follow_ups()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(v);
        var other = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(other);
        foreach (var id in new[] { v.Id!.Value, other.Id!.Value })
        {
            using var c = db.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "INSERT INTO TestIssues (SessionID, TestID, TestName, OpenedDate, VerificationID) " +
                              $"VALUES (0, 'verification:{id}:w1', 'North', '2026-11-07', {id})";
            cmd.ExecuteNonQuery();
        }

        ShieldingVerificationManager.Delete(v.Id!.Value);
        Assert.Equal(1, CountRows(db, "TestIssues"));                       // the other verification's follow-up stays
        DeleteChecks.AssertNoOrphans(db);

        EquipmentManager.DeleteUnit(unitId);
        Assert.Equal(0, CountRows(db, "TestIssues"));
        DeleteChecks.AssertNoOrphans(db);
    }

    [Fact]
    public void Deleting_an_unsigned_design_or_unit_removes_its_verifications_but_a_signed_one_blocks_both()
    {
        using var db = TestDatabase.Create();
        var (unitA, designA) = AddDesign(db, "SN-A", "Site A");
        var (unitB, designB) = AddDesign(db, "SN-B", "Site B");
        var (unitC, designC) = AddDesign(db, "SN-C", "Site C");
        var a = NewVerification(unitA, designA);
        a.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(a);
        ShieldingVerificationManager.Save(NewVerification(unitA, designA));
        ShieldingVerificationManager.Save(NewVerification(unitB, designB));
        ShieldingVerificationManager.Save(NewVerification(unitC, designC));

        // A signed verification is the record of a survey: its design and its unit can't be deleted (D-6).
        ShieldingVerificationManager.Sign(a.Id!.Value, "T. Physicist", null, DateTime.Today);
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.DeleteDesign(designA.DesignID));
        Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteUnit(unitA));
        Assert.Equal(2, ShieldingVerificationManager.GetForDesign(designA.DesignID!.Value).Count);   // the refusal removed nothing
        Assert.NotNull(ShieldingManager.GetDesign(designA.DesignID));

        ShieldingManager.DeleteDesign(designB.DesignID);
        Assert.Empty(ShieldingVerificationManager.GetForDesign(designB.DesignID!.Value));
        Assert.Single(ShieldingVerificationManager.GetForDesign(designA.DesignID!.Value), v => !v.IsSigned);

        EquipmentManager.DeleteUnit(unitC);
        Assert.Empty(ShieldingVerificationManager.GetForUnit(unitC));
        Assert.Empty(ShieldingManager.GetDesignsForUnit(unitC));            // the unit's designs go too
    }

    [Fact]
    public void Invalid_verifications_are_refused()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);

        var noDesign = NewVerification(unitId, design);
        noDesign.DesignId = 0;
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(noDesign));

        var badUnit = NewVerification(unitId, design);
        badUnit.ReadingUnit = "furlongs";
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(badUnit));

        var badFraction = NewVerification(unitId, design);
        badFraction.PassFraction = 1.5;
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(badFraction));

        var orphan = NewVerification(unitId, design);
        orphan.Points[0].BarrierKey = "";
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(orphan));
        Assert.Empty(ShieldingVerificationManager.GetForDesign(design.DesignID!.Value));
    }

    [Fact]
    public void Older_databases_get_the_verification_tables()
    {
        var path = Path.Combine(TestEnvironment.Root, $"legacy_{Guid.NewGuid():N}.db");
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.dbLocation_test = path;
        try
        {
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE ShieldingDesigns (ID INTEGER PRIMARY KEY AUTOINCREMENT, UnitID INTEGER NOT NULL, Name TEXT NOT NULL);
                                  CREATE TABLE ShieldingBarriers (ID INTEGER PRIMARY KEY AUTOINCREMENT, DesignID INTEGER NOT NULL, Name TEXT NOT NULL);
                                  """;
                cmd.ExecuteNonQuery();
            }

            ShieldingManager.CreateTables();
            ShieldingManager.CreateTables();                                     // idempotent

            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                foreach (var (table, column) in new[]
                         {
                             ("ShieldingVerifications", "SourceReferenceDate"), ("ShieldingVerifications", "SignedDate"),
                             ("ShieldingVerifications", "PassFraction"), ("ShieldingVerificationBarriers", "BarrierKey"),
                             ("ShieldingVerificationPoints", "InferredLeadEquivalent"), ("ShieldingVerificationPoints", "BelowDetection")
                         })
                    Assert.True(Db.HasColumn(c, table, column), $"{table}.{column}");
            }

            Assert.Empty(ShieldingVerificationManager.GetForDesign(1));
        }
        finally
        {
            GlobalConfig.dbLocation_test = previous;
            SqliteConnection.ClearAllPools();
        }
    }

    private static long CountRows(TestDatabase db, string table)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)cmd.ExecuteScalar()!;
    }

    [Fact]
    public void Survey_and_source_reference_times_round_trip_null_stays_null_and_are_audited()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(v);
        var plain = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.Null(plain.SurveyTime);
        Assert.Null(plain.SourceReferenceTime);
        Assert.Equal(plain.Date, plain.SurveyMoment);

        v.SurveyTime = new TimeSpan(14, 30, 0);
        v.SourceReferenceTime = new TimeSpan(8, 5, 0);
        ShieldingVerificationManager.Save(v);
        var loaded = ShieldingVerificationManager.Get(v.Id.Value)!;
        Assert.Equal(new TimeSpan(14, 30, 0), loaded.SurveyTime);
        Assert.Equal(new TimeSpan(8, 5, 0), loaded.SourceReferenceTime);
        Assert.Equal(new DateTime(2026, 11, 7, 14, 30, 0), loaded.SurveyMoment);
        Assert.Equal(new DateTime(2020, 1, 1, 8, 5, 0), loaded.SourceReferenceMoment);
        Assert.Equal(new DateTime(2026, 11, 7), loaded.Date);                    // the day column keeps its meaning
        var audit = AuditTrail.For(ShieldingVerificationManager.Entity, v.Id.Value.ToString());
        Assert.Contains(audit, e => e.Field == "SurveyTime" && e.NewValue == "14:30");
        Assert.Contains(audit, e => e.Field == "SourceReferenceTime" && e.NewValue == "08:05");

        v.SurveyTime = null;
        ShieldingVerificationManager.Save(v);
        Assert.Null(ShieldingVerificationManager.Get(v.Id.Value)!.SurveyTime);
    }

    [Fact]
    public void Using_a_check_source_copies_its_reference_time_and_a_bad_time_is_refused()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        v.UseCheckSource(new Olympus_2.Models.Testing.TestInstrument
        {
            Name = "Tc-99m vial", Nuclide = "Tc-99m", Activity = 740, ActivityUnit = ActivityUnits.MegaBecquerel,
            ActivityReferenceDate = new DateTime(2026, 11, 7), ActivityReferenceTime = new TimeSpan(8, 0, 0)
        });
        Assert.Equal(new TimeSpan(8, 0, 0), v.SourceReferenceTime);
        v.UseCheckSource(null);
        Assert.Null(v.SourceReferenceTime);

        v.SurveyTime = TimeSpan.FromHours(24);
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(v));
    }
}
