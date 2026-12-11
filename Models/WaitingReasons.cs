using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// What an open item waits on (shared block 11): one list for every record that can be put on hold (a follow-up's Waiting on,
/// FUP.03; a board task's blocked flag). Stored as the reason word, with a free note beside it on the record. Shown as
/// "Waiting on parts".
/// </summary>
public static class WaitingReasons
{
    public const string Client = "Client", ServiceEngineer = "Service engineer", Parts = "Parts", Internal = "Internal", Other = "Other";

    /// <summary>Every reason, in the order the pickers offer them.</summary>
    public static readonly IReadOnlyList<string> All = new[] { Client, ServiceEngineer, Parts, Internal, Other };

    /// <summary>The reason is one of <see cref="All"/> (exact text).</summary>
    public static bool IsKnown(string? reason) => reason is not null && All.Contains(reason, StringComparer.Ordinal);

    /// <summary>"Waiting on parts", "Waiting on service engineer", "Waiting (other)".</summary>
    public static string Label(string reason) => reason == Other ? "Waiting (other)" : "Waiting on " + reason.ToLowerInvariant();

    /// <summary>The label with the note: "Waiting on parts · tube on order".</summary>
    public static string Label(string reason, string? note) =>
        string.IsNullOrWhiteSpace(note) ? Label(reason) : $"{Label(reason)} · {note.Trim()}";
}
