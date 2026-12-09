using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Simulation;

/// <summary>Acquire a Series (SRD-09): the Drafts of a sweep, grouped.</summary>
public static partial class SimulationManager
{
    /// <summary>
    /// Makes one Draft per value from the study <paramref name="sourceId"/>: its sources, snapshots, placement, physics, quality, notes and
    /// seed (the same seed, so only the swept parameter differs), its set-up <paramref name="settings"/> with <paramref name="parameter"/> set
    /// to the value, named "&lt;name&gt; · 80 kV", made by the signed-in account, in one new <see cref="StudyGroupKind.Sweep"/> group whose role
    /// is the value's label. The source study is left as it is. Each is audited as a creation. Returns the new ids in the order of the values.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or its sources can't be copied.</exception>
    public static IReadOnlyList<int> CreateSeries(int sourceId, StudySettings settings, SeriesParameter parameter, IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(values);
        SimRadAccess.EnsureCanWrite();
        var source = Get(sourceId) ?? throw new InvalidOperationException(NotFoundMessage);
        if (source.PhantomId is null && string.IsNullOrWhiteSpace(source.BuiltInPhantomKey)) throw new InvalidOperationException(PhantomSourceMessage);
        if (source.SimulatedUnitId is null && string.IsNullOrWhiteSpace(source.BuiltInUnitKey)) throw new InvalidOperationException(UnitSourceMessage);
        var group = Guid.NewGuid().ToString("N");
        var ids = new List<int>(values.Count);
        foreach (var value in values)
        {
            var valued = AcquisitionSeries.With(settings, parameter, value);
            ids.Add(CreateStudy(new SimulatedStudy
            {
                Name = AcquisitionSeries.StudyName(source.Name, parameter, value, MaxNameLength),
                PhantomId = source.PhantomId, BuiltInPhantomKey = source.BuiltInPhantomKey, PhantomSnapshotJson = source.PhantomSnapshotJson,
                SimulatedUnitId = source.SimulatedUnitId, BuiltInUnitKey = source.BuiltInUnitKey, UnitSnapshotJson = source.UnitSnapshotJson,
                PlacementJson = valued.PlacementJson(), ParametersJson = valued.ParametersJson(), PhysicsJson = valued.PhysicsJson(),
                Quality = valued.Quality, Seed = source.Seed, Notes = source.Notes, IsDemo = false,
                GroupUid = group, GroupKind = StudyGroupKind.Sweep, GroupRole = AcquisitionSeries.Label(parameter, value),
            }));
        }
        return ids;
    }
}
