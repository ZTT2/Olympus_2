using Olympus_2.Models;

namespace Olympus_2.Tests.Floorplan;

/// <summary>The floorplan's source list: old single-source designs, per-barrier selection and workload shares.</summary>
public class FloorplanSourcesTests
{
    private static FloorplanModel Room()
    {
        var m = new FloorplanModel();
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" });
        m.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 3, Height = 3, Name = "Office A" });
        m.Zones.Add(new FloorplanZone { X = 3, Y = -3, Width = 3, Height = 3, Name = "Office B" });
        m.Sources.Add(new FloorplanSource { X = 1, Y = 2, Label = "Table" });   // 2 m from the wall
        m.Sources.Add(new FloorplanSource { X = 5, Y = 1, Label = "Bucky" });   // 1 m from the wall
        return m;
    }

    [Fact]
    public void A_design_saved_with_one_source_loads_into_the_list()
    {
        const string old = "{\"Walls\":[],\"Zones\":[],\"Items\":[],\"Source\":{\"X\":2,\"Y\":3,\"Label\":\"Tube\",\"PatientsPerWeek\":120,\"WorkloadPerPatient\":2.5},\"GridSize\":0.25}";
        var m = FloorplanModel.FromJson(old);
        var s = Assert.Single(m.Sources);
        Assert.Equal(2, s.X);
        Assert.Equal(3, s.Y);
        Assert.Equal("Tube", s.Label);
        Assert.Equal(120, s.PatientsPerWeek);
        Assert.Equal(FloorplanSourceKinds.XrayTube, s.Kind);
        Assert.False(m.IsEmpty);
    }

    [Fact]
    public void Sources_round_trip_and_the_old_property_is_not_written()
    {
        var m = Room();
        m.Sources[1].Kind = FloorplanSourceKinds.NmSourceLocation;
        m.Sources[1].LinkedItemId = "item1";
        m.Walls[0].SourceIds = new List<string> { m.Sources[0].Id };
        var json = m.ToJson();
        Assert.DoesNotContain("\"Source\":", json);

        var copy = FloorplanModel.FromJson(json);
        Assert.Equal(2, copy.Sources.Count);
        Assert.Equal(m.Sources[0].Id, copy.Sources[0].Id);
        Assert.Equal(FloorplanSourceKinds.NmSourceLocation, copy.Sources[1].Kind);
        Assert.Equal("item1", copy.Sources[1].LinkedItemId);
        Assert.Equal(new[] { m.Sources[0].Id }, copy.Walls[0].SourceIds);
    }

    [Fact]
    public void Every_source_is_included_unless_the_wall_singles_some_out()
    {
        var m = Room();
        var wall = m.Walls[0];
        Assert.Equal(2, m.IncludedSources(wall).Count);

        wall.SourceIds = new List<string> { m.Sources[0].Id };
        Assert.Same(m.Sources[0], Assert.Single(m.IncludedSources(wall)));

        wall.SourceIds = new List<string> { "gone" };            // stale ids fall back to all
        Assert.Equal(2, m.IncludedSources(wall).Count);
    }

    [Fact]
    public void Distance_and_area_come_from_the_nearest_included_source()
    {
        var m = Room();
        var wall = m.Walls[0];
        Assert.Equal(1.3, m.DistanceFor(wall)!.Value, 9);          // Bucky
        Assert.Equal("Office B", m.AdjacentZoneFor(wall)!.Name);
        Assert.Equal(2.3, m.DistanceFor(wall, m.Sources[0]), 9);

        wall.SourceIds = new List<string> { m.Sources[0].Id };    // Table only
        Assert.Equal(2.3, m.DistanceFor(wall)!.Value, 9);
        Assert.Equal("Office A", m.AdjacentZoneFor(wall)!.Name);
    }

    [Fact]
    public void Sources_without_their_own_workload_share_the_designs_equally()
    {
        var m = Room();
        m.Sources.Add(new FloorplanSource { X = 3, Y = 4, Label = "Mobile", PatientsPerWeek = 10, WorkloadPerPatient = 3 });
        var c = m.ContributionsFor(m.Walls[0], 100, 1.5);

        Assert.Equal(3, c.Count);
        Assert.Equal(50, c[0].PatientsPerWeek);            // 100 shared by Table and Bucky
        Assert.Equal(50, c[1].PatientsPerWeek);
        Assert.Equal(1.5, c[0].WorkloadPerPatient);
        Assert.Equal(10, c[2].PatientsPerWeek);            // its own
        Assert.Equal(3, c[2].WorkloadPerPatient);
        Assert.Equal(2.3, c[0].Distance, 9);
        Assert.Equal(1.3, c[1].Distance, 9);

        // Singling out a source keeps its share: the others still take their part of the design workload.
        m.Walls[0].SourceIds = new List<string> { m.Sources[0].Id };
        Assert.Equal(50, Assert.Single(m.ContributionsFor(m.Walls[0], 100, 1.5)).PatientsPerWeek);
    }

    [Fact]
    public void One_source_carries_the_design_workload_and_is_not_combined()
    {
        var m = Room();
        m.Sources.RemoveAt(1);
        m.Sources[0].PatientsPerWeek = 999;                // ignored: the design's workload is used
        var c = Assert.Single(m.ContributionsFor(m.Walls[0], 100, 1));
        Assert.Equal(100, c.PatientsPerWeek);
        Assert.Null(m.CombinedSourcesFor(m.Walls[0], 100, 1));
        Assert.NotNull(Room().CombinedSourcesFor(Room().Walls[0], 100, 1));
        Assert.Null(Room().CombinedSourcesFor(null, 100, 1));
        Assert.Null(Room().CombinedSourcesFor(Room().Walls[0], null, 1));   // nothing to share
    }

    [Fact]
    public void Removing_a_source_drops_it_from_walls_that_singled_it_out()
    {
        var m = Room();
        var wall = m.Walls[0];
        wall.SourceIds = new List<string> { m.Sources[1].Id };
        m.RemoveSource(m.Sources[1]);
        Assert.Single(m.Sources);
        Assert.Null(wall.SourceIds);
    }

    [Fact]
    public void Adding_moving_and_removing_sources_are_tracked()
    {
        var m = Room();
        var count = 0;
        using var tracker = new FloorplanChangeTracker(m);
        tracker.Changed += () => count++;
        m.Sources[0].X = 2;                                // existing source moved
        var s = new FloorplanSource();
        m.Sources.Add(s);                                  // added
        s.Y = 4;                                           // added source moved
        m.Walls[0].SourceIds = new List<string> { s.Id };  // barrier singles one out
        m.Sources.Remove(s);                               // removed
        s.X = 9;                                           // no longer tracked
        Assert.Equal(5, count);
    }

    [Fact]
    public void Unlabelled_sources_are_numbered()
    {
        var m = new FloorplanModel();
        m.Sources.Add(new FloorplanSource { Label = "Tube" });
        m.Sources.Add(new FloorplanSource { Label = null });
        Assert.Equal("Tube", m.SourceLabel(m.Sources[0]));
        Assert.Equal("Source 2", m.SourceLabel(m.Sources[1]));
        Assert.Equal("CT isocentre", FloorplanSourceKinds.DisplayName(FloorplanSourceKinds.CtIsocentre));
    }
}
