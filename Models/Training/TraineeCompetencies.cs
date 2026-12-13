using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>A supervised trainee's competency list, as the testing dialog shows it beside the trainee's testing (SPH.10, read-only).</summary>
public sealed record TraineeCompetencyList(User Trainee, IReadOnlyList<CompetencyStatus> Statuses)
{
    /// <summary>"B. Okafor · 2 of 8 signed · 1 ready to sign".</summary>
    public string Summary
    {
        get
        {
            var ready = Statuses.Count(s => s.State == CompetencyState.ReadyToSign);
            return $"{Trainee.DisplayName} · {Competencies.Summary(Statuses)}" + (ready > 0 ? $" · {ready} ready to sign" : "");
        }
    }
}

/// <summary>Finds the supervised trainee of a testing session and reads that trainee's competency list (SPH.10).</summary>
public static class TraineeCompetencies
{
    /// <summary>
    /// The supervised trainee whose testing this is: the signed-in account when it is a trainee with a supervisor, else the account named
    /// as the session's physicist when that one is (a supervisor opening a trainee's test). Null otherwise (pure).
    /// </summary>
    public static User? TraineeOf(User? signedIn, string? physicist, IEnumerable<User> accounts)
    {
        if (signedIn is { IsSupervisedTrainee: true }) return signedIn;
        if (string.IsNullOrWhiteSpace(physicist)) return null;
        var name = physicist.Trim();
        return accounts.FirstOrDefault(u => u.IsSupervisedTrainee && string.Equals(u.DisplayName?.Trim(), name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The trainee's list, or null when the testing is not a supervised trainee's (reads the database).</summary>
    public static TraineeCompetencyList? Read(User? signedIn, string? physicist)
    {
        var trainee = signedIn is { IsSupervisedTrainee: true } ? signedIn
            : string.IsNullOrWhiteSpace(physicist) ? null
            : TraineeOf(null, physicist, UserManager.GetUsers());
        if (trainee?.UserId is not { } id) return null;
        return new TraineeCompetencyList(trainee, Competencies.StatusOf(Competencies.ResultsOf(id), Competencies.SignOffsOf(id)));
    }
}
