using System;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// Who may do what in Sim Med (D152). Every signed-in account opens Sim Med; client accounts too. Physicists and
/// administrators change any scenario or saved library entry; a client account only its own (others' are read-only to it,
/// and it can copy them). A Trainee account (access level, D163) has the same rights as a client account here. Only the owner
/// or an administrator deletes. Runs: physicists and administrators see every run; a client or Trainee account sees the runs
/// it owns and those it is a trainee on. Nobody signed in means start-up or the test suite,
/// which may do anything. The sync service applies the same owner rule to what a client account pushes (§10.2).
/// </summary>
public static class SimMedAccess
{
    public const string SignInMessage = "Sign in to save Sim Med scenarios and runs.";
    public const string NotYoursMessage = "This belongs to someone else. Copy it to make your own version.";
    public const string DeleteMessage = "Only the person who made this, or an administrator, can delete it.";

    private static User? Me => GlobalConfig.currentUser;

    public static bool CanOpen(User? user) => user is not null;

    public static bool IsStaff(User? user) => user?.CanUsePhysicistApplications == true;

    /// <summary>True when the account may change a row owned by <paramref name="ownerUserId"/>.</summary>
    public static bool CanEdit(User? user, int ownerUserId) => user is null || IsStaff(user) || user.UserId == ownerUserId;

    public static bool CanEdit(int ownerUserId) => CanEdit(Me, ownerUserId);

    /// <summary>True when the account may delete a row owned by <paramref name="ownerUserId"/>.</summary>
    public static bool CanDelete(User? user, int ownerUserId) => user is null || user.IsAdministrator || user.UserId == ownerUserId;

    public static bool CanDelete(int ownerUserId) => CanDelete(Me, ownerUserId);

    /// <summary>True when the account may see a run: staff all, anyone the runs they own or took part in.</summary>
    public static bool CanSee(User? user, SimRunRecord run) =>
        user is null || IsStaff(user) || user.UserId == run.OwnerUserId || run.Trainees.Any(t => t.UserId is { } id && id == user.UserId);

    /// <summary>The signed-in account's id, for a new row's owner.</summary>
    /// <exception cref="InvalidOperationException">Nobody is signed in, or the account has not been saved.</exception>
    public static int OwnerForNewRow() => Me?.UserId ?? throw new InvalidOperationException(SignInMessage);

    internal static void EnsureCanEdit(int ownerUserId)
    {
        if (!CanEdit(ownerUserId)) throw new UnauthorizedAccessException(NotYoursMessage);
    }

    internal static void EnsureCanDelete(int ownerUserId)
    {
        if (!CanDelete(ownerUserId)) throw new UnauthorizedAccessException(DeleteMessage);
    }
}
