using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services;

/// <summary>
/// Asks the Claude second reader about a stored test session before it is signed (B3.31, shared block #34): reads the session, the unit's
/// up to <see cref="SecondReader.HistoryCount"/> earlier completed sessions and its modality, make and model, then asks
/// (<see cref="SecondReader.Prompt"/>). Only when the person presses Ask Claude on a computer with a key.
/// </summary>
public static class SecondReaderAssistant
{
    /// <summary>The session and its history as the prompt has them, read from the database; null when the session is gone.</summary>
    public static (TestSession Session, IReadOnlyList<TestSession> History, string? Unit)? Read(int sessionId)
    {
        if (TestManager.GetSession(sessionId) is not { } session) return null;
        var history = TestManager.GetSessions(session.UnitId)
            .Where(s => s.Id != session.Id && s.Status is TestSession.Complete or TestSession.Imported && s.TestDate <= session.TestDate)
            .Take(SecondReader.HistoryCount)
            .Select(s => TestManager.GetSession(s.Id!.Value)?.Counted())
            .OfType<TestSession>().ToList();
        return (session.Counted(), history, SecondReader.UnitText(EquipmentManager.GetUnit(session.UnitId)));
    }

    /// <summary>The questions for the session; throws <see cref="ClaudeApiException"/> on a network or API error.</summary>
    public static async Task<List<SecondReaderQuestion>> AskAsync(int sessionId, bool includeNotes = false, CancellationToken cancel = default)
    {
        if (await Task.Run(() => Read(sessionId), cancel).ConfigureAwait(false) is not { } read) return [];
        var answer = await ClaudeClient.AskAsync(SecondReader.Instructions, SecondReader.Prompt(read.Session, read.History, read.Unit, includeNotes), 2_000,
            TimeSpan.FromSeconds(120), "medium", cancel).ConfigureAwait(false);
        return SecondReader.ParseText(answer, read.Session);
    }
}
