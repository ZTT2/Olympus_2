using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// Who may change what in Sim Rad (D163). Administrators and physicists change any study, phantom, simulated unit and
/// reconstruction (deleting a study stays own-only for physicists, <see cref="SimulationManager.CanDelete"/>). A trainee account
/// makes new ones and changes, runs or deletes only those it made (<c>CreatedBy</c>, its user name, ignoring case); it can
/// duplicate anyone's study to get its own copy. Client accounts change nothing. Nobody signed in means start-up or the test
/// suite, which may do anything. Every Sim Rad write calls one of the guards here first.
/// </summary>
public static class SimRadAccess
{
    public const string NotYoursMessage = "This belongs to someone else. Duplicate it to make your own version.";

    /// <summary>True when the account may make new Sim Rad work (staff and trainees).</summary>
    public static bool CanWrite(User? user) => user is null || user.CanUseEducationApplications;

    /// <summary>True when the account may change a row made by <paramref name="createdBy"/>.</summary>
    public static bool CanChange(User? user, string? createdBy) =>
        user is null || user.CanUsePhysicistApplications || (user.CanUseEducationApplications && IsOwner(user, createdBy));

    /// <summary>True when <paramref name="createdBy"/> is the account's user name (ignoring case and surrounding spaces).</summary>
    public static bool IsOwner(User user, string? createdBy) =>
        !string.IsNullOrWhiteSpace(createdBy) && string.Equals(user.Username?.Trim(), createdBy.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The <c>CreatedBy</c> for a new row: a trainee's own user name whatever was asked (so it can't make a row in another's
    /// name); for anyone else <paramref name="requested"/>, or the signed-in account when blank.
    /// </summary>
    public static string OwnerForNewRow(string? requested) =>
        GlobalConfig.currentUser is { IsTrainee: true } trainee
            ? trainee.Username?.Trim() ?? AuditTrail.CurrentUserName
            : string.IsNullOrWhiteSpace(requested) ? AuditTrail.CurrentUserName : requested.Trim();

    /// <exception cref="UnauthorizedAccessException">The account may not make Sim Rad work.</exception>
    public static void EnsureCanWrite(User? user)
    {
        if (!CanWrite(user)) ClientAccess.EnsureCanEdit(user);
    }

    public static void EnsureCanWrite() => EnsureCanWrite(GlobalConfig.currentUser);

    /// <exception cref="UnauthorizedAccessException">The account may not change a row made by <paramref name="createdBy"/>.</exception>
    public static void EnsureCanChange(User? user, string? createdBy)
    {
        EnsureCanWrite(user);
        if (!CanChange(user, createdBy)) throw new UnauthorizedAccessException(NotYoursMessage);
    }

    /// <summary>
    /// Checks the account may change a study (and so its reconstructions and jobs). Staff and nobody signed in pass without a
    /// query; for a trainee the study's <c>CreatedBy</c> is read (an unknown study is refused like another's).
    /// </summary>
    public static void EnsureCanChangeStudy(int studyId, User? user)
    {
        EnsureCanWrite(user);
        if (user is null || user.CanUsePhysicistApplications) return;
        EnsureCanChange(user, CreatedBy("SELECT CreatedBy FROM SimulatedStudies WHERE ID = $id", studyId));
    }

    public static void EnsureCanChangeStudy(int studyId) => EnsureCanChangeStudy(studyId, GlobalConfig.currentUser);

    /// <summary><see cref="EnsureCanChangeStudy(int, User?)"/> for the study a reconstruction belongs to.</summary>
    public static void EnsureCanChangeReconstruction(int reconstructionId, User? user)
    {
        EnsureCanWrite(user);
        if (user is null || user.CanUsePhysicistApplications) return;
        EnsureCanChange(user, CreatedBy("""
                                        SELECT s.CreatedBy FROM SimulationReconstructions r
                                        JOIN SimulatedStudies s ON s.ID = r.StudyID WHERE r.ID = $id
                                        """, reconstructionId));
    }

    public static void EnsureCanChangeReconstruction(int reconstructionId) => EnsureCanChangeReconstruction(reconstructionId, GlobalConfig.currentUser);

    /// <summary>Checks the signed-in account may change or delete a saved phantom (0 = a new one).</summary>
    public static void EnsureCanChangePhantom(int phantomId) =>
        EnsureCanChangeRow("SELECT CreatedBy FROM Phantoms WHERE ID = $id", phantomId);

    /// <summary>Checks the signed-in account may change or delete a simulated unit (0 = a new one).</summary>
    public static void EnsureCanChangeSimulatedUnit(int unitId) =>
        EnsureCanChangeRow("SELECT CreatedBy FROM SimulatedUnits WHERE ID = $id", unitId);

    private static void EnsureCanChangeRow(string sql, int id)
    {
        var user = GlobalConfig.currentUser;
        EnsureCanWrite(user);
        if (id == 0 || user is null || user.CanUsePhysicistApplications) return;
        EnsureCanChange(user, CreatedBy(sql, id));
    }

    private static string? CreatedBy(string sql, int id) => Db.Query(sql, r => r.Str(0), ("$id", id)).FirstOrDefault();
}
