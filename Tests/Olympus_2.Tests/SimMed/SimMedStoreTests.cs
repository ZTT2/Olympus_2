using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.SimMed;

/// <summary>
/// Sim Med storage (D152): scenarios, saved drugs and comorbidities, and runs read back as saved; the owner and
/// administrator rules of <see cref="SimMedAccess"/>; a client account sees its own runs and those it took part in.
/// </summary>
public class SimMedStoreTests
{
    private static User Add(string username, int level)
    {
        var user = new User { Username = username, FirstName = username, LastName = "Test", AccessLevel = level };
        user.UserId = UserManager.AddUser(user, "secret123");
        return user;
    }

    private static T As<T>(User user, Func<T> act)
    {
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = user;
        try
        {
            return act();
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    private static void As(User user, Action act) => As(user, () => { act(); return 0; });

    private static SimRunRecord NewRun(Scenario? scenario, params SimRunTrainee[] trainees)
    {
        var trend = new SimTrend();
        var v = PatientPresets.NormalAdult.Vitals;
        for (var t = 0; t < 120; t++) trend.Add(t, v with { HeartRate = 80 + t % 7 }, t < 60 ? CardiacRhythm.Sinus : CardiacRhythm.AtrialFibrillation);
        return new SimRunRecord
        {
            Scenario = scenario, ScenarioName = scenario?.Name, Patient = scenario?.Patient ?? SimPatient.Default,
            Events = [new SimEvent(3, "Tourniquet", SimEventKind.Note, SimEventLane.Bleeding, VitalsSnapshot.Of(v), "tourniquet")],
            Trend = trend, StartedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc),
            EndedAt = new DateTime(2026, 12, 2, 10, 2, 0, DateTimeKind.Utc), DurationSeconds = 120, Trainees = [.. trainees]
        };
    }

    [Fact]
    public void A_scenario_reads_back_as_it_was_saved()
    {
        using var db = TestDatabase.Create();
        var me = Add("instructor", AccessLevels.Physicist);
        var original = BuiltInScenarios.MotorcycleCrash with
        {
            Patient = BuiltInScenarios.MotorcycleCrash.Patient.With(Comorbidity.Copd, true)
                .With(new CustomComorbidity("custom-abc", "Other", "Long COVID", "LC", "Tires", new ResponseModifiers(Shock: 1.3)), true)
        };
        var id = As(me, () => SimMedStore.Save(new SavedScenario { Scenario = original }));

        var back = SimMedStore.Scenario(id)!;
        Assert.Equal(SimMedJson.Write(original), SimMedJson.Write(back.Scenario));
        Assert.Equal(me.UserId, back.OwnerUserId);
        Assert.Equal("instructor Test", back.OwnerName);
        Assert.False(string.IsNullOrEmpty(back.Uid));
        Assert.True(back.Scenario.Patient.Has(Comorbidity.Copd));
        Assert.Equal(1.3, back.Scenario.Patient.Modifiers.Shock, 3);
    }

    [Fact]
    public void Every_built_in_scenario_survives_a_round_trip_through_json()
    {
        foreach (var scenario in BuiltInScenarios.All)
        {
            var json = SimMedJson.Write(scenario);
            Assert.Equal(json, SimMedJson.Write(SimMedJson.Read<Scenario>(json)));
        }
    }

    [Fact]
    public void A_scenario_file_carries_the_saved_drugs_it_uses_and_refuses_a_newer_format()
    {
        var drug = SimDrugs.Ketamine with { Key = "custom-k2", Name = "Esketamine" };
        SimDrugs.UseCustom([drug]);
        try
        {
            var scenario = BuiltInScenarios.MotorcycleCrash with
            {
                Phases = [.. BuiltInScenarios.MotorcycleCrash.Phases.Select((p, i) => i == 0 ? p with { Expected = [.. p.Expected, new ExpectedAction("custom-k2", 60)] } : p)]
            };
            var file = SimMedJson.ReadFile(SimMedJson.WriteFile(scenario));
            Assert.Equal("Esketamine", Assert.Single(file.Drugs!).Name);
            Assert.Equal(scenario.Name, file.Scenario.Name);

            var newer = SimMedJson.WriteFile(scenario).Replace("\"version\": 1", "\"version\": 99");
            Assert.Contains("newer Olympus", Assert.Throws<JsonException>(() => SimMedJson.ReadFile(newer)).Message);
            Assert.Throws<JsonException>(() => SimMedJson.ReadFile("{\"hello\": 1}"));
        }
        finally
        {
            SimDrugs.UseCustom([]);
        }
    }

    [Fact]
    public void Saved_drugs_and_comorbidities_get_custom_keys_and_join_the_libraries()
    {
        using var db = TestDatabase.Create();
        var me = Add("instructor", AccessLevels.Physicist);
        try
        {
            As(me, () => SimMedStore.Save(new SavedDrug { Drug = SimDrugs.Ketamine with { Name = "Ketamine (dilute)" } }));
            As(me, () => SimMedStore.Save(new SavedComorbidity
            {
                Comorbidity = new CustomComorbidity("", "Other", "Frailty", "Frail", "Less reserve", new ResponseModifiers(PressureFall: 1.4))
            }));

            SimMedStore.LoadLibraries();
            var drug = Assert.Single(SimDrugs.Custom);
            Assert.StartsWith(SimDrugs.CustomPrefix, drug.Key);
            Assert.Equal("Ketamine (dilute)", SimDrugs.Find(drug.Key)!.Name);
            Assert.Contains(SimActions.All(), a => a.Key == drug.Key);
            Assert.StartsWith(Comorbidities.CustomPrefix, Assert.Single(Comorbidities.Custom).Key);
        }
        finally
        {
            SimDrugs.UseCustom([]);
            Comorbidities.UseCustom([]);
        }
    }

    [Fact]
    public void A_run_reads_back_with_its_events_trend_rhythm_and_trainees()
    {
        using var db = TestDatabase.Create();
        var me = Add("instructor", AccessLevels.Physicist);
        var nurse = Add("nurse", AccessLevels.Client);
        var run = NewRun(BuiltInScenarios.MotorcycleCrash, new SimRunTrainee(nurse.UserId, null, "Airway"), new SimRunTrainee(null, "Dr Kim", "Lead"));
        run.TeamLabel = "Team B";
        var id = As(me, () => SimMedStore.Save(run));

        var back = As(me, () => SimMedStore.Run(id))!;
        Assert.Equal(120, back.Trend.Count);
        Assert.Equal("AtrialFibrillation", back.Trend.Rhythm[^1]);
        Assert.Equal("Tourniquet", Assert.Single(back.Events).Text);
        Assert.Equal(BuiltInScenarios.MotorcycleCrash.Name, back.Scenario!.Name);
        Assert.Equal("Team B", back.TeamLabel);
        Assert.Equal(["nurse Test", "Dr Kim"], back.Trainees.Select(t => t.DisplayName));
        Assert.Equal(["Airway", "Lead"], back.Trainees.Select(t => t.Role));
    }

    [Fact]
    public void A_client_sees_its_own_runs_and_the_runs_it_took_part_in_and_staff_see_all()
    {
        using var db = TestDatabase.Create();
        var staff = Add("instructor", AccessLevels.Physicist);
        var nurse = Add("nurse", AccessLevels.Client);
        var other = Add("other", AccessLevels.Client);
        var withNurse = As(staff, () => SimMedStore.Save(NewRun(null, new SimRunTrainee(nurse.UserId, null, "Airway"))));
        As(staff, () => SimMedStore.Save(NewRun(null)));
        var nursesOwn = As(nurse, () => SimMedStore.Save(NewRun(null)));

        Assert.Equal(3, SimMedStore.Runs(staff).Count);
        Assert.Equal(new[] { withNurse, nursesOwn }.Order(), SimMedStore.Runs(nurse).Select(r => r.Id).Order());
        Assert.Empty(SimMedStore.Runs(other));
        Assert.Null(As(other, () => SimMedStore.Run(withNurse)));
        Assert.NotNull(As(nurse, () => SimMedStore.Run(withNurse)));
    }

    [Fact]
    public void A_client_changes_only_its_own_rows_and_only_the_owner_or_an_administrator_deletes()
    {
        using var db = TestDatabase.Create();
        var admin = Add("boss", AccessLevels.Administrator);
        var staff = Add("instructor", AccessLevels.Physicist);
        var colleague = Add("colleague", AccessLevels.Physicist);
        var nurse = Add("nurse", AccessLevels.Client);
        var staffScenario = As(staff, () => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.MotorcycleCrash }));
        var nurseScenario = As(nurse, () => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.StrokeOnAnticoagulant }));

        // A client account can't change a staff scenario, but can change its own; staff can change any.
        Assert.Throws<UnauthorizedAccessException>(() =>
            As(nurse, () => SimMedStore.Save(new SavedScenario { Id = staffScenario, Scenario = BuiltInScenarios.MotorcycleCrash with { Name = "Mine now" } })));
        As(nurse, () => SimMedStore.Save(new SavedScenario { Id = nurseScenario, Scenario = BuiltInScenarios.StrokeOnAnticoagulant with { Name = "My stroke" } }));
        As(colleague, () => SimMedStore.Save(new SavedScenario { Id = nurseScenario, Scenario = BuiltInScenarios.StrokeOnAnticoagulant with { Name = "Edited" } }));
        Assert.Equal("Edited", SimMedStore.Scenario(nurseScenario)!.Name);

        // Deletes: a colleague can't; the owner and an administrator can.
        Assert.Throws<UnauthorizedAccessException>(() => As(colleague, () => SimMedStore.DeleteScenario(staffScenario)));
        As(admin, () => SimMedStore.DeleteScenario(staffScenario));
        As(nurse, () => SimMedStore.DeleteScenario(nurseScenario));
        Assert.Empty(SimMedStore.Scenarios());
    }

    [Fact]
    public void Deleting_a_scenario_keeps_its_runs_and_their_snapshot()
    {
        using var db = TestDatabase.Create();
        var me = Add("instructor", AccessLevels.Physicist);
        var scenario = As(me, () => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.MotorcycleCrash }));
        var run = NewRun(BuiltInScenarios.MotorcycleCrash);
        run.ScenarioId = scenario;
        var runId = As(me, () => SimMedStore.Save(run));

        As(me, () => SimMedStore.DeleteScenario(scenario));

        var back = As(me, () => SimMedStore.Run(runId))!;
        Assert.Null(back.ScenarioId);
        Assert.Equal(BuiltInScenarios.MotorcycleCrash.Name, back.Scenario!.Name);
    }

    [Fact]
    public void Saving_needs_someone_signed_in_and_a_name()
    {
        using var db = TestDatabase.Create();
        var me = Add("instructor", AccessLevels.Physicist);
        Assert.Throws<InvalidOperationException>(() => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.MotorcycleCrash }));
        Assert.Throws<ArgumentException>(() => As(me, () => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.MotorcycleCrash with { Name = "  " } })));
    }

    [Fact]
    public void A_row_written_by_a_newer_olympus_is_left_out_not_a_crash()
    {
        using var db = TestDatabase.Create();
        var me = Add("instructor", AccessLevels.Physicist);
        As(me, () => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.MotorcycleCrash }));
        using (var c = db.Open())
            Db.Execute(c, "INSERT INTO SimMedScenarios (Name, DefinitionJson, OwnerUserID, CreatedAt, ModifiedAt) VALUES ('Future', '[1,2', $o, '2030-01-01', '2030-01-01')",
                ("$o", me.UserId));

        Assert.Equal(BuiltInScenarios.MotorcycleCrash.Name, Assert.Single(SimMedStore.Scenarios()).Name);
    }
}
