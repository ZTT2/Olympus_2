using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Training;

/// <summary>One artifact flashcard (SPH.11): an image with one fault, the names to choose from and the answer.</summary>
public sealed record Flashcard(string Key, ArtifactKind Artifact, double Strength, string Answer, IReadOnlyList<string> Choices, string Explanation);

/// <summary>Where one card stands for one account: its box (1 = asked most often) and when it is due again.</summary>
public sealed record FlashcardProgress(string CardKey, int Box, DateTime DueAt);

/// <summary>
/// Artifact flashcards with spaced review (SPH.11, glossary: flashcard box): Leitner boxes 1 to 5. A right answer moves the card up a
/// box and asks it again after the box's interval; a wrong answer puts it back in box 1, due again in ten minutes. Progress is stored
/// per account (<c>TrainingFlashcards</c>, synced) so it follows the trainee between computers.
/// </summary>
public static class Flashcards
{
    public const int Boxes = 5;

    /// <summary>How long a card waits in each box before it is asked again (box 1 to 5).</summary>
    public static readonly TimeSpan[] Intervals = [TimeSpan.FromMinutes(10), TimeSpan.FromDays(1), TimeSpan.FromDays(3), TimeSpan.FromDays(7), TimeSpan.FromDays(14)];

    /// <summary>The name a card uses for an artifact.</summary>
    public static string NameOf(ArtifactKind kind) => kind switch
    {
        ArtifactKind.Cupping => "Cupping (non-uniformity)",
        ArtifactKind.Ring => "Ring artifact",
        ArtifactKind.Streak => "Streaks",
        ArtifactKind.Noise => "High noise",
        ArtifactKind.GridLines => "Grid lines",
        ArtifactKind.DeadLine => "Dead detector line",
        ArtifactKind.Gradient => "Uneven field (gradient)",
        ArtifactKind.Offset => "CT number offset",
        _ => "No fault"
    };

    private static readonly (ArtifactKind Kind, double Strength, string Why)[] Deck =
    [
        (ArtifactKind.Cupping, 12, "The centre is darker than the edge: beam hardening or a shifted bowtie filter."),
        (ArtifactKind.Ring, 25, "Circles centred on the isocentre: one detector channel reads differently."),
        (ArtifactKind.Streak, 60, "Straight bright and dark lines through the centre: tube arcing or a dense object."),
        (ArtifactKind.Noise, 10, "Grain all over, no pattern: too few photons for the set technique."),
        (ArtifactKind.GridLines, 30, "Fine parallel lines: a grid that does not move or is fitted wrongly."),
        (ArtifactKind.DeadLine, 120, "One straight line at the same place every time: a detector row that reads nothing."),
        (ArtifactKind.Gradient, 30, "Brighter on one side: heel effect or a field off the detector's centre."),
        (ArtifactKind.Offset, 15, "Uniform, but water is not 0 HU: a calibration offset."),
        (ArtifactKind.None, 0, "Nothing wrong: uniform, normal noise, water at 0 HU.")
    ];

    /// <summary>The built-in deck: one card per fault, each offering every fault name.</summary>
    public static IReadOnlyList<Flashcard> All { get; } = Deck
        .Select(d => new Flashcard($"card-{d.Kind.ToString().ToLowerInvariant()}", d.Kind, d.Strength, NameOf(d.Kind),
            Deck.Select(x => NameOf(x.Kind)).ToList(), d.Why))
        .ToList();

    /// <summary>The progress after an answer (pure).</summary>
    public static FlashcardProgress Answer(string cardKey, FlashcardProgress? before, bool right, DateTime now)
    {
        var box = right ? Math.Min(Boxes, (before?.Box ?? 0) + 1) : 1;
        return new FlashcardProgress(cardKey, box, now + (right ? Intervals[box - 1] : Intervals[0]));
    }

    /// <summary>
    /// The card to ask next (pure): a due card from the lowest box first, then a card never asked; null when nothing is due.
    /// </summary>
    public static Flashcard? Next(IReadOnlyList<Flashcard> cards, IReadOnlyDictionary<string, FlashcardProgress> progress, DateTime now,
        string? skip = null)
    {
        var due = cards.Where(c => c.Key != skip && progress.TryGetValue(c.Key, out var p) && p.DueAt <= now)
            .OrderBy(c => progress[c.Key].Box).ThenBy(c => progress[c.Key].DueAt).FirstOrDefault();
        return due ?? cards.FirstOrDefault(c => c.Key != skip && !progress.ContainsKey(c.Key));
    }

    /// <summary>When the next card is due, when none is due now; null when every card is due or new.</summary>
    public static DateTime? NextDue(IReadOnlyDictionary<string, FlashcardProgress> progress) =>
        progress.Count == 0 ? null : progress.Values.Min(p => p.DueAt);

    public static Dictionary<string, FlashcardProgress> ProgressOf(int userId)
    {
        using var c = Db.Open();
        if (!Db.TableExists(c, "TrainingFlashcards")) return [];
        return Db.Query(c, "SELECT CardKey, Box, DueAt FROM TrainingFlashcards WHERE UserID = $user ORDER BY AnsweredAt",
                r => new FlashcardProgress(r.Str(0) ?? string.Empty, r.Int(1) ?? 1, r.Date(2) ?? DateTime.MinValue), ("$user", userId))
            .GroupBy(p => p.CardKey).ToDictionary(g => g.Key, g => g.Last());
    }

    /// <summary>Stores one card's progress for <paramref name="userId"/> (one row per account and card).</summary>
    public static void Save(int userId, FlashcardProgress progress, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(progress);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        (string, object?)[] values = [("$user", userId), ("$card", progress.CardKey), ("$box", progress.Box), ("$due", progress.DueAt), ("$now", now)];
        // In place, so the row keeps its Uid and syncs as an edit (no delete and new row per answer).
        if (Db.Execute(tx, "UPDATE TrainingFlashcards SET Box = $box, DueAt = $due, AnsweredAt = $now WHERE UserID = $user AND CardKey = $card", values) == 0)
            Db.Execute(tx, "INSERT INTO TrainingFlashcards (UserID, CardKey, Box, DueAt, AnsweredAt) VALUES ($user, $card, $box, $due, $now)", values);
        tx.Commit();
    }
}
