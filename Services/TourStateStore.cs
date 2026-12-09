using System;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>One account's first-run tour state on this computer.</summary>
public sealed class TourUserState
{
    /// <summary>The account started the tour once (from the offer or from Settings); the offer is not shown again.</summary>
    public bool Taken { get; set; }

    /// <summary>The account chose "Don't ask again" on the offer.</summary>
    public bool DontAsk { get; set; }
}

/// <summary>
/// Keeps each account's <see cref="TourUserState"/> in <c>tour.json</c> in the data folder, keyed by account ID
/// (<see cref="AccountStateStore{T}"/>: local to this computer, never synced).
/// </summary>
/// <param name="path">The file; read each time, so the store follows the data folder in use.</param>
public sealed class TourStateStore(Func<string> path) : AccountStateStore<TourUserState>(path, FileName)
{
    public const string FileName = "tour.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static TourStateStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
