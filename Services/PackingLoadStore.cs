using System;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models.Planning;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's <see cref="PackingLoadTicks"/> (the Packing List's ticks, TEQ.07) in <c>packing.json</c> in the data folder,
/// keyed by account ID (<see cref="AccountStateStore{T}"/>: local to this computer, never synced).
/// </summary>
public sealed class PackingLoadStore(Func<string> path) : AccountStateStore<PackingLoadTicks>(path, FileName)
{
    public const string FileName = "packing.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static PackingLoadStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
