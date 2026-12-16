using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

public class User
{
    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string? EMail { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? ZIP { get; set; }
    public string? OfficeNumber { get; set; }
    public string? AvatarPath { get; set; }
    public string? Title { get; set; }
    public string? Role { get; set; }

    /// <summary>0 = administrator; see <see cref="AccessLevels"/>.</summary>
    public int? AccessLevel { get; set; }

    public DateTime? LastLogin { get; set; }

    /// <summary>The user must choose a new password (set for new accounts and password resets).</summary>
    public bool PasswordResetRequired { get; set; }

    /// <summary>
    /// A client account marked "Can enter Daily QC" on the Admin page (D305): a site technologist who adds Daily QC records for
    /// its own sites' units. Set by administrators only; meaningless for other access levels.
    /// </summary>
    public bool CanEnterDailyQc { get; set; }

    /// <summary>
    /// Q77: the modalities a client account is limited to at its sites, as stored (a JSON list, <c>Olympus.Sync.Contracts.ClientArea</c>), or
    /// "All" or null for every modality. Saving a null leaves the stored limit as it is (only "All" takes it away), so an editor that does not show
    /// it can't remove it. Set by administrators only; meaningless for other access levels.
    /// </summary>
    public string? ClientModalities { get; set; }

    /// <summary>The stored limit when this copy was read. A save that did not change it leaves the limit that is stored then (Q77).</summary>
    internal (bool Known, string? Value) ModalitiesRead { get; init; }

    /// <summary>
    /// A trainee's supervisor (D306): the physicist or administrator account that reviews and signs the trainee's tests. Set by
    /// administrators only; null for other access levels. A trainee without one tests nothing.
    /// </summary>
    public int? SupervisorId { get; set; }

    /// <summary>
    /// ADM.03: when an administrator suspended the account (UTC), or null. A suspended account can't sign in; its name stays on
    /// audit entries and tests. Set by administrators only.
    /// </summary>
    public DateTime? SuspendedDate { get; set; }

    /// <summary>
    /// ADM.10: the last day the account may sign in (a trainee's, locum's or contractor's access end date), or null for no end.
    /// Set by administrators only.
    /// </summary>
    public DateTime? ActiveUntil { get; set; }

    /// <summary>
    /// D326: an administrator marked the account as a senior reviewer. Under the reviewer rule Senior reviewers only these
    /// accounts review tests (a trainee's test still goes to its supervisor). Set by administrators only; meaningful for accounts
    /// that may sign tests.
    /// </summary>
    public bool SeniorReviewer { get; set; }

    /// <summary>
    /// ADM.16: the account's permissions changed from its access level, as stored (<c>+Key</c> allowed, <c>-Key</c> not allowed;
    /// see <see cref="Permissions"/>). Set by administrators only, in Administration › Permissions; counts only on a physicist account.
    /// </summary>
    public string? PermissionOverrides { get; set; }

    /// <summary>A physicist or administrator marked as a senior reviewer (<see cref="SeniorReviewer"/>).</summary>
    public bool IsSeniorReviewer => SeniorReviewer && CanUsePhysicistApplications;

    public bool IsSuspended => SuspendedDate is not null;

    /// <summary>ADM.10: the access end date has passed on <paramref name="today"/>.</summary>
    public bool AccessEnded(DateTime today) => ActiveUntil is { } last && today.Date > last.Date;

    /// <summary>ADM.03, ADM.10: neither suspended nor past its access end date.</summary>
    public bool CanSignIn(DateTime today) => !IsSuspended && !AccessEnded(today);

    /// <summary>A trainee account with a supervisor (D306): it may test units (Draft and Complete), never sign.</summary>
    public bool IsSupervisedTrainee => IsTrainee && SupervisorId is not null;

    /// <summary>A client account that may enter Daily QC (<see cref="CanEnterDailyQc"/>): it sees the Daily QC page.</summary>
    public bool IsDailyQcTechnologist => AccessLevel == AccessLevels.Client && CanEnterDailyQc;

    public bool IsAdministrator => AccessLevel == AccessLevels.Administrator;

    /// <summary>Administrators and physicists; clients only see the client applications.</summary>
    public bool CanUsePhysicistApplications => Permissions.Has(this, Permission.PhysicistPages);

    /// <summary>A trainee account: education and training pages only (D163).</summary>
    public bool IsTrainee => AccessLevel == AccessLevels.Trainee;

    /// <summary>Administrators, physicists and trainees: Sim Rad, CBT, Resources and the DICOM Viewer (D163).</summary>
    public bool CanUseEducationApplications => Permissions.Has(this, Permission.EducationPages);

    /// <summary>"First Last", falling back to the username (the sync service names a client account the same way, D305).</summary>
    public string DisplayName => Olympus.Sync.Contracts.ClientWrites.DisplayName(FirstName, LastName, Username);

    public string AccessLevelName => AccessLevels.Name(AccessLevel);

    /// <summary>Up to two capital letters from <see cref="DisplayName"/> ("Jane Smith" → "JS"), for the account button.</summary>
    public string Initials
    {
        get
        {
            return InitialsOf(DisplayName);
        }
    }

    /// <summary>Up to two capital letters from a name: the first letters of its first and last word ("?" when blank).</summary>
    public static string InitialsOf(string? name)
    {
        var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant(),
        };
    }

    public string LastLoginDisplay =>
        LastLogin?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture) ?? "Never";

    public User Clone() => (User)MemberwiseClone();
}

/// <summary>
/// User access levels. Lower numbers have more rights:
/// <list type="bullet">
/// <item>0 Administrator: everything, including the Admin page.</item>
/// <item>1 Physicist: the physicist and client applications.</item>
/// <item>2 Client: the client applications only.</item>
/// </list>
/// Everyone can use the Settings page for their own account.
/// </summary>
public static class AccessLevels
{
    public const int Administrator = 0;
    public const int Physicist = 1;
    public const int Client = 2;

    /// <summary>Education and training only: Sim Rad, Sim Med, CBT, Resources (read-only) and the DICOM Viewer (D163).</summary>
    public const int Trainee = 3;

    /// <summary>New accounts start here unless the administrator chooses otherwise.</summary>
    public const int Default = Physicist;

    public static readonly IReadOnlyList<KeyValuePair<int, string>> All = new[]
    {
        new KeyValuePair<int, string>(Administrator, "Administrator"),
        new KeyValuePair<int, string>(Physicist, "Physicist"),
        new KeyValuePair<int, string>(Client, "Client"),
        new KeyValuePair<int, string>(Trainee, "Trainee")
    };

    public static string Name(int? level) =>
        level is { } l && All.FirstOrDefault(a => a.Key == l) is { Value: { } name } ? name : $"Level {level?.ToString() ?? "—"}";

    public static IReadOnlyList<string> Names => All.Select(a => a.Value).ToArray();

    public static int FromName(string? name) =>
        All.FirstOrDefault(a => string.Equals(a.Value, name, StringComparison.OrdinalIgnoreCase)) is { Value: not null } m
            ? m.Key
            : Default;

    /// <summary>Equipment Manager, Shielding, Resources and the Dashboard. Unknown levels get the least access.</summary>
    public static bool CanUsePhysicistApplications(int? level) => level is Administrator or Physicist;

    /// <summary>
    /// The education and training pages (Sim Rad, CBT, Resources, DICOM Viewer): administrators, physicists and trainees. Sim Med
    /// is open to every account (D152). Unknown levels get the least access.
    /// </summary>
    public static bool CanUseEducationApplications(int? level) => level is Administrator or Physicist or Trainee;
}
