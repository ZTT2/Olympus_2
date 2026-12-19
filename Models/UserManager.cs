using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models;

/// <summary>
/// Reads and changes accounts in the Users table (Admin page, Settings page and sign-in).
/// <para>
/// Passwords are stored as salted PBKDF2 hashes (<see cref="PasswordHasher"/>), never as entered.
/// Databases from earlier builds kept them in plain text; <see cref="UpgradeStoredPasswords"/> converts
/// those at start-up, so existing accounts keep their passwords.
/// </para>
/// </summary>
public static partial class UserManager
{
    private const string Columns =
        "ID, Username, FirstName, LastName, Title, Role, AccessLevel, PasswordResetFlag, Photopath, AddressLine1, " +
        "AddressLine2, City, State, ZIP, OfficeNumber, Email, Phone, LastLoggedIn, CanEnterDailyQc, SupervisorID, SuspendedDate, ActiveUntil, SeniorReviewer, PermissionOverrides, ClientModalities";

    public static List<User> GetUsers() =>
        Olympus_2.Data.Db.Query($"SELECT {Columns} FROM Users ORDER BY AccessLevel, LastName COLLATE NOCASE, FirstName COLLATE NOCASE, Username COLLATE NOCASE", Read);

    public static User? GetUser(int? id) =>
        id is null ? null : Olympus_2.Data.Db.QueryFirst($"SELECT {Columns} FROM Users WHERE ID = $id", Read, ("$id", id));

    /// <summary>
    /// Checks a username and password and returns the account, or null. Usernames are matched exactly, as before.
    /// <para>
    /// The sign-in time is recorded only when the account may sign in straight away; an account that must
    /// choose a new password (<see cref="User.PasswordResetRequired"/>) is recorded by <see cref="RecordSignIn"/>
    /// once it has done so.
    /// </para>
    /// </summary>
    public static User? Authenticate(string? username, string? password, bool recordSignIn = true)
    {
        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password)) return null;
        using var connection = Olympus_2.Data.Db.Open();
        int? id = null;
        string? stored = null;
        var accounts = Olympus_2.Data.Db.Query(connection, "SELECT ID, Password FROM Users WHERE Username = $username",
            r => (Id: r.GetInt32(0), Password: r.Str(1)), ("$username", username));
        foreach (var account in accounts)
        {
            if (PasswordHasher.Verify(password, account.Password))
            {
                id = account.Id;
                stored = account.Password;
                break;
            }
        }

        // Take as long for an unknown username as for a wrong password, so timing doesn't reveal which accounts exist.
        if (accounts.Count == 0) PasswordHasher.Verify(password, UnknownUserHash.Value);
        if (id is null) return null;

        // Hashes made with an older, lower work factor are brought up to date while the password is at hand.
        if (PasswordHasher.NeedsRehash(stored)) StorePassword(connection, id.Value, password, transaction: null);

        var user = GetUser(id);
        if (recordSignIn && user is { PasswordResetRequired: false }) user = RecordSignIn(id);
        return user;
    }

    /// <summary>Records the sign-in time and returns the up-to-date account.</summary>
    public static User? RecordSignIn(int? userId)
    {
        if (userId is null) return null;
        Olympus_2.Data.Db.Execute("UPDATE Users SET LastLoggedIn = $now WHERE ID = $id",
            ("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$id", userId));
        return GetUser(userId);
    }

    /// <summary>
    /// Replaces any plain-text passwords (from builds before hashing) with hashes of the same password.
    /// Safe to run at every start-up: accounts that are already hashed are left alone. Returns how many changed.
    /// </summary>
    public static int UpgradeStoredPasswords()
    {
        using var connection = Olympus_2.Data.Db.Open();
        var plain = Olympus_2.Data.Db.Query(connection, "SELECT ID, Password FROM Users", r => (Id: r.GetInt32(0), Password: r.Str(1) ?? string.Empty))
            .Where(row => !PasswordHasher.IsHash(row.Password)).ToList();

        if (plain.Count == 0) return 0;
        using var transaction = Db.BeginWrite(connection);
        foreach (var (id, password) in plain) StorePassword(connection, id, password, transaction);
        transaction.Commit();
        return plain.Count;
    }

    /// <summary>Creates an account; returns its ID. With <see cref="User.PasswordResetRequired"/> set, they must choose a new password when they first sign in.</summary>
    public static int AddUser(User user, string password)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can add accounts.");
        ValidateProfile(user);
        ValidatePassword(password);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        EnsureUniqueUsername(connection, transaction, user.Username!, null);
        var id = InsertUser(transaction, user, password);
        transaction.Commit();
        return id;
    }

    /// <summary>Saves profile details and access level (not the password).</summary>
    public static void UpdateUser(User user)
    {
        if (user.UserId is null) throw new ArgumentException("The account has not been saved yet.");
        EnsureCanUpdate(user, stored: null);   // other accounts: refused before anything is read
        ValidateProfile(user);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // Read inside the write transaction: the permission check and the audit "before" values see the row the update replaces.
        var before = Db.QueryFirst(transaction, $"SELECT {Columns} FROM Users WHERE ID = $id", Read, ("$id", user.UserId));
        EnsureCanUpdate(user, before);
        EnsureUniqueUsername(connection, transaction, user.Username!, user.UserId);
        if (user.AccessLevel != AccessLevels.Administrator && IsLastAdministrator(connection, user.UserId, transaction))
            throw new InvalidOperationException(LastAdministratorRefusal);
        UpdateProfile(transaction, user, before);
        transaction.Commit();
    }

    /// <summary>
    /// Saves the account editor in one transaction (administrators only): creates the account with
    /// <paramref name="newPassword"/> (required then, hashed as <see cref="AddUser"/> does) or updates its profile and access
    /// level, replaces its client sites with <paramref name="clientSiteIds"/> and, when <paramref name="pinChanged"/>, pins it
    /// to <paramref name="pinReleaseId"/> or clears its pin (null). Any failure writes nothing, and a new account's
    /// <see cref="User.UserId"/> is null again, so saving again creates it. For an existing account
    /// <paramref name="newPassword"/> must be null: its password changes only through <see cref="SetPassword"/>.
    /// </summary>
    public static int SaveAccount(User user, string? newPassword, IReadOnlyCollection<int> clientSiteIds, int? pinReleaseId, bool pinChanged)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can save accounts.");
        var isNew = user.UserId is null;
        ValidateProfile(user);
        if (isNew) ValidatePassword(newPassword);
        else if (newPassword is not null) throw new ArgumentException("Use Reset Password to change the password of an existing account.");

        try
        {
            using var connection = Olympus_2.Data.Db.Open();
            using var transaction = Db.BeginWrite(connection);
            EnsureUniqueUsername(connection, transaction, user.Username!, user.UserId);
            EnsureEndDateLeavesAnAdministrator(transaction, user);
            if (isNew)
            {
                InsertUser(transaction, user, newPassword!);
            }
            else
            {
                if (user.AccessLevel != AccessLevels.Administrator && IsLastAdministrator(connection, user.UserId, transaction))
                    throw new InvalidOperationException(LastAdministratorRefusal);
                // Read in the transaction, so the audited old values are the ones this update replaces.
                var before = Olympus_2.Data.Db.Query(transaction, $"SELECT {Columns} FROM Users WHERE ID = $id", Read, ("$id", user.UserId))
                    .FirstOrDefault() ?? throw new InvalidOperationException("The account no longer exists.");
                UpdateProfile(transaction, user, before);
            }

            var id = user.UserId!.Value;
            ClientAccess.SetSites(transaction, id, clientSiteIds);
            if (pinChanged)
            {
                if (pinReleaseId is { } releaseId) ReleaseManager.SetPin(transaction, id, releaseId);
                else ReleaseManager.ClearPin(transaction, id);
            }

            transaction.Commit();
            return id;
        }
        catch
        {
            if (isNew) user.UserId = null;   // InsertUser set it, and the insert was rolled back
            throw;
        }
    }

    /// <summary>
    /// Import Accounts… (ADM.12): creates every row's account in one transaction, each with its own random temporary password
    /// (<see cref="NewTemporaryPassword"/>) that it must change at first sign-in, and a client account's sites. Administrators
    /// only; administrator accounts are refused. Any failure (a username taken meanwhile) writes nothing. Returns the accounts
    /// created with their temporary passwords, for the administrator to hand out: they are not kept anywhere else.
    /// </summary>
    /// <param name="how">The audit's word for how the accounts came: "imported" (Import Accounts…) or "invited" (Invite a Client…, ADM.11).</param>
    public static IReadOnlyList<ImportedAccount> ImportAccounts(IReadOnlyList<AccountImportRow> rows, string how = "imported")
    {
        ArgumentNullException.ThrowIfNull(rows);
        ClientAccess.EnsureAdministrator("Only an administrator can import accounts.");
        if (rows.Any(r => r.IsSkipped)) throw new ArgumentException("Leave the skipped rows out.");
        foreach (var row in rows)
        {
            ValidateProfile(row.User);
            if (row.User.AccessLevel == AccessLevels.Administrator)
                throw new InvalidOperationException("Administrator accounts are not imported: add them one at a time.");
        }

        var created = new List<ImportedAccount>(rows.Count);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        try
        {
            foreach (var row in rows)
            {
                row.User.PasswordResetRequired = true;
                EnsureUniqueUsername(connection, transaction, row.User.Username!, null);
                var password = NewTemporaryPassword();
                var id = InsertUser(transaction, row.User, password, how);
                if (row.User.AccessLevel == AccessLevels.Client && row.SiteIds.Count > 0) ClientAccess.SetSites(transaction, id, row.SiteIds);
                created.Add(new ImportedAccount(row.User.Username!.Trim(), password));
            }
            transaction.Commit();
        }
        catch
        {
            foreach (var row in rows) row.User.UserId = null;   // the inserts were rolled back
            throw;
        }
        return created;
    }

    /// <summary>The characters of a temporary password: letters and digits that can't be mistaken for one another when read out.</summary>
    private const string TemporaryPasswordCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    /// <summary>A random temporary password of 12 characters (about 70 bits), from the system's cryptographic random source.</summary>
    public static string NewTemporaryPassword() =>
        System.Security.Cryptography.RandomNumberGenerator.GetString(TemporaryPasswordCharacters, 12);

    private const string LastAdministratorRefusal = "This is the only administrator account. Make another account an administrator first.";

    /// <summary>Inserts the account and its audit row in the caller's transaction; sets <see cref="User.UserId"/> and returns it.</summary>
    private static int InsertUser(SqliteTransaction transaction, User user, string password, string? how = null)
    {
        EnsureValidSupervisor(transaction, user);
        var id = (int)Olympus_2.Data.Db.Insert(transaction, """
                                                            INSERT INTO Users (Username, Password, PasswordResetFlag, AccessLevel, FirstName, LastName, Title, Role,
                                                                               OfficeNumber, Email, Phone, CanEnterDailyQc, SupervisorID, ActiveUntil, SeniorReviewer, ClientModalities)
                                                            VALUES ($username, $password, $reset, $level, $first, $last, $title, $role, $office, $email, $phone, $qc, $supervisor, $activeUntil, $senior, $area)
                                                            """,
            [.. ProfileParameters(user), ("$password", PasswordHasher.Hash(password)), ("$reset", user.PasswordResetRequired ? 1 : 0)]);
        user.UserId = id;
        Olympus_2.Models.Audit.AuditTrail.Record(transaction, "User", id.ToString(CultureInfo.InvariantCulture),
            Olympus_2.Models.Audit.AuditTrail.Created, null, null, CreatedSummary(user, how));
        return id;
    }

    /// <summary>The audit text of a new account: its username and access level, its access end date (ADM.10) and how it came: "imported" (ADM.12) or "invited" (ADM.11).</summary>
    private static string CreatedSummary(User user, string? how) =>
        $"{user.Username!.Trim()}, {user.AccessLevelName}"
        + (AreaAudit(user) is { } area ? $", only {area}" : "")
        + (DayText(user.ActiveUntil) is { } until ? $", active until {until}" : "")
        + (how is null ? "" : ", " + how);

    /// <summary>Updates the profile and access level and records the changes against <paramref name="before"/>; returns the rows updated.</summary>
    private static int UpdateProfile(SqliteTransaction transaction, User user, User? before)
    {
        EnsureValidSupervisor(transaction, user);
        var updated = Olympus_2.Data.Db.Execute(transaction, """
                                                             UPDATE Users SET Username = $username, AccessLevel = $level, FirstName = $first, LastName = $last,
                                                                 Title = $title, Role = $role, OfficeNumber = $office, Email = $email, Phone = $phone,
                                                                 CanEnterDailyQc = $qc, SupervisorID = $supervisor, ActiveUntil = $activeUntil, SeniorReviewer = $senior, ClientModalities = COALESCE($area, ClientModalities)
                                                             WHERE ID = $id
                                                             """, [.. ProfileParameters(user), ("$id", user.UserId)]);
        if (before is not null)
            Olympus_2.Models.Audit.AuditTrail.RecordChanges(transaction, "User", user.UserId!.Value.ToString(CultureInfo.InvariantCulture),
                new (string, string?, string?)[]
                {
                    ("Username", before.Username, user.Username),
                    ("AccessLevel", before.AccessLevelName, user.AccessLevelName),
                    ("FirstName", before.FirstName, user.FirstName),
                    ("LastName", before.LastName, user.LastName),
                    ("Title", before.Title, user.Title.NullIfBlank()),
                    ("Role", before.Role, user.Role),
                    ("OfficeNumber", before.OfficeNumber, user.OfficeNumber.NullIfBlank()),
                    ("Email", before.EMail, user.EMail),
                    ("Phone", before.PhoneNumber, user.PhoneNumber),
                    ("CanEnterDailyQc", YesNo(before.IsDailyQcTechnologist), YesNo(user.IsDailyQcTechnologist)),
                    ("SupervisorID", SupervisorText(before), SupervisorText(user)),
                    ("ActiveUntil", DayText(before.ActiveUntil), DayText(user.ActiveUntil)),
                    ("SeniorReviewer", YesNo(before.IsSeniorReviewer), YesNo(user.IsSeniorReviewer)),
                    ("ClientModalities", AreaAudit(before), AreaToStore(user) is null ? AreaAudit(before) : AreaAudit(user)),
                });
        return updated;
    }

    /// <summary>
    /// Sets a new password (administrators only). <paramref name="requireChange"/> makes the user choose
    /// another before their next sign-in completes.
    /// </summary>
    public static void SetPassword(int? userId, string newPassword, bool requireChange = false)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can reset another account's password.");
        WriteNewPassword(userId, newPassword, requireChange, ownChange: false);
    }

    /// <summary>
    /// Stores the new password's hash and writes one audit row (field <c>Password</c>) naming the account and whether it was
    /// reset by an administrator or changed by its owner, never the password or its hash (WP-03d, M09-2, M04-3). A change made
    /// before sign-in completes (the forced change) is recorded in the account's own name.
    /// </summary>
    private static void WriteNewPassword(int? userId, string newPassword, bool requireChange, bool ownChange)
    {
        if (userId is null) throw new ArgumentException("The account has not been saved yet.");
        ValidatePassword(newPassword);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var username = Olympus_2.Data.Db.Query(transaction, "SELECT Username FROM Users WHERE ID = $id", r => r.Str(0), ("$id", userId))
            .FirstOrDefault() ?? throw new InvalidOperationException("The account no longer exists.");
        Olympus_2.Data.Db.Execute(transaction, "UPDATE Users SET Password = $password, PasswordResetFlag = $reset WHERE ID = $id",
            ("$password", PasswordHasher.Hash(newPassword)), ("$reset", requireChange ? 1 : 0), ("$id", userId));

        var what = ownChange
            ? $"Changed for {username} with the current password"
            : $"Reset for {username}{(requireChange ? ", new password required at next sign-in" : "")}";
        Olympus_2.Models.Audit.AuditTrail.Record(transaction, "User", userId.Value.ToString(CultureInfo.InvariantCulture),
            Olympus_2.Models.Audit.AuditTrail.Changed, "Password", null, what,
            user: ownChange && GlobalConfig.currentUser is null ? username : null);
        transaction.Commit();
    }

    /// <summary>
    /// Writes one audit row (field <c>Signature</c>) for an uploaded or removed signature picture of the account. Only the account's
    /// owner or an administrator may change it.
    /// </summary>
    public static void RecordSignatureChange(int userId, bool removed)
    {
        EnsureMayChangeSignature(userId);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Olympus_2.Models.Audit.AuditTrail.Record(transaction, "User", userId.ToString(CultureInfo.InvariantCulture),
            Olympus_2.Models.Audit.AuditTrail.Changed, "Signature", null, removed ? "Removed" : "Uploaded");
        transaction.Commit();
    }

    /// <summary>Throws unless the signed-in user is the account's owner or an administrator.</summary>
    public static void EnsureMayChangeSignature(int userId)
    {
        var current = GlobalConfig.currentUser;
        if (current is not null && current.UserId != userId && !current.IsAdministrator)
            throw new UnauthorizedAccessException("Only the account's owner or an administrator can change its signature.");
    }

    /// <summary>Changes your own password after checking the current one.</summary>
    public static void ChangePassword(int? userId, string currentPassword, string newPassword)
    {
        if (userId is null) throw new ArgumentException("No account is signed in.");
        if (GlobalConfig.currentUser is { IsAdministrator: false } signedIn && signedIn.UserId != userId)
            throw new UnauthorizedAccessException("You can only change your own password.");
        using (var connection = Olympus_2.Data.Db.Open())
        {
            if (!PasswordHasher.Verify(currentPassword, Olympus_2.Data.Db.Scalar<string>(connection, "SELECT Password FROM Users WHERE ID = $id", ("$id", userId))))
                throw new InvalidOperationException("The current password is incorrect.");
        }

        if (newPassword == currentPassword)
            throw new ArgumentException("Choose a password different from the current one.");
        WriteNewPassword(userId, newPassword, requireChange: false, ownChange: true);
    }

    public const string SuspendOwnRefusal = "You can't suspend the account you're signed in with.";
    public const string EndOwnRefusal = "You can't set an access end date on the account you're signed in with.";
    public const string LastActiveAdministratorRefusal =
        "This is the only administrator account that can still sign in. Make another account an administrator first.";

    /// <summary>
    /// ADM.03: suspends the account (it can't sign in; its name stays on audit entries and tests) or makes it active again.
    /// Administrators only; never your own account, nor the last administrator that can still sign in. Audited (field
    /// <c>Suspended</c>). Doing it twice changes nothing.
    /// </summary>
    public static void SetSuspended(int userId, bool suspended)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can suspend accounts.");
        if (suspended && userId == GlobalConfig.currentUser?.UserId) throw new InvalidOperationException(SuspendOwnRefusal);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Olympus_2.Data.Db.Query(transaction, $"SELECT {Columns} FROM Users WHERE ID = $id", Read, ("$id", userId))
            .FirstOrDefault() ?? throw new InvalidOperationException("The account no longer exists.");
        if (before.IsSuspended == suspended) return;
        if (suspended && before.IsAdministrator && !HasOtherActiveAdministrator(transaction, userId))
            throw new InvalidOperationException(LastActiveAdministratorRefusal);
        Olympus_2.Data.Db.Execute(transaction, "UPDATE Users SET SuspendedDate = $at WHERE ID = $id",
            ("$at", suspended ? DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) : null), ("$id", userId));
        Olympus_2.Models.Audit.AuditTrail.Record(transaction, "User", userId.ToString(CultureInfo.InvariantCulture),
            Olympus_2.Models.Audit.AuditTrail.Changed, "Suspended", YesNo(!suspended), YesNo(suspended));
        transaction.Commit();
    }

    /// <summary>
    /// ADM.10: an access end date never locks out the account saving it, nor the last administrator that can still sign in.
    /// Read in the save's transaction.
    /// </summary>
    private static void EnsureEndDateLeavesAnAdministrator(SqliteTransaction transaction, User user)
    {
        if (user.ActiveUntil is null) return;
        if (user.UserId is { } id && id == GlobalConfig.currentUser?.UserId) throw new InvalidOperationException(EndOwnRefusal);
        if (user.IsAdministrator && !HasOtherActiveAdministrator(transaction, user.UserId))
            throw new InvalidOperationException(LastActiveAdministratorRefusal);
    }

    /// <summary>Another administrator account that is not suspended and whose access has not ended.</summary>
    private static bool HasOtherActiveAdministrator(SqliteTransaction transaction, int? userId) =>
        Olympus_2.Data.Db.Query(transaction, $"SELECT {Columns} FROM Users WHERE AccessLevel = $admin AND ($id IS NULL OR ID <> $id)", Read,
            ("$admin", AccessLevels.Administrator), ("$id", userId)).Any(u => u.CanSignIn(DateTime.Today));

    private static string? DayText(DateTime? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Deletes an account. The last administrator and the signed-in account cannot be deleted.</summary>
    public static void DeleteUser(int? userId, int? signedInUserId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete accounts.");
        if (userId is null) return;
        if (userId == signedInUserId)
            throw new InvalidOperationException("You can't delete the account you're signed in with.");
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (IsLastAdministrator(connection, userId, transaction))
            throw new InvalidOperationException("This is the only administrator account and can't be deleted.");
        var stored = Olympus_2.Data.Db.Query(transaction, "SELECT Username, AccessLevel FROM Users WHERE ID = $id",
            r => (Username: r.Str(0), Level: r.Str(1)), ("$id", userId));
        var tasks = CalendarTaskCount(transaction, userId);
        if (tasks > 0)
            throw new InvalidOperationException(
                $"\"{stored.FirstOrDefault().Username}\" has {tasks.Plural("task")} that {(tasks == 1 ? "is" : "are")} not archived yet (assigned to, created by or approved by this account). " +
                "Delete or reassign those tasks first, then delete the account.");
        // A logbook is a trainee's record of training hours: it is kept. A resident who left has the account suspended, not deleted (Q98).
        if (Olympus_2.Data.Db.QueryFirst(transaction, "SELECT COUNT(*) FROM LogbookEntries WHERE UserID = $id", r => r.GetInt32(0), ("$id", userId)) > 0)
            throw new InvalidOperationException($"\"{stored.FirstOrDefault().Username}\" has logbook lines, and a logbook is kept. Suspend the account instead of deleting it.");
        // Archived tasks keep the assignee's name as text and pass to the administrator who deletes the account.
        CalendarTaskRepository.ForgetUser(transaction, userId.Value, signedInUserId);
        // The account's custom window/level presets go first: WindowLevelPresets.UserID references Users(ID).
        Olympus_2.Models.Imaging.WindowPresetManager.ForgetUser(transaction, userId.Value);
        Olympus_2.Models.Simulation.UserSimulationSettingsManager.ForgetUser(transaction, userId.Value);
        Olympus_2.Models.Training.TrainingSchema.ForgetUser(transaction, userId.Value);
        AccountPreferences.ForgetUser(transaction, userId.Value);
        Olympus_2.Models.Planning.TimeOffStore.ForgetUser(transaction, userId.Value);
        Olympus_2.Models.Planning.WorkCoverStore.ForgetUser(transaction, userId.Value);
        Olympus_2.Models.Compliance.Credentials.ForgetUser(transaction, userId.Value);   // Q41, Q97, Q98: the account's own compliance rows go with it
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM TeamSkills WHERE UserID = $id", ("$id", userId));
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM BadgeReaders WHERE UserID = $id", ("$id", userId));   // the right goes with the account
        Olympus_2.Data.Db.Execute(transaction, "UPDATE TrainingRecords SET UserID = NULL WHERE UserID = $id", ("$id", userId));
        Olympus_2.Models.Money.VisitExpenses.ForgetUser(transaction, userId.Value);   // Q47: the costs stay, with the name
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM Reminders WHERE UserID = $id", ("$id", userId));   // Q8, Q22: an account's own rows go with it
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM Watches WHERE UserID = $id", ("$id", userId));
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM ScheduledSends WHERE UserID = $id", ("$id", userId));
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM ProblemReports WHERE UserID = $id", ("$id", userId));
        // B3.01 to B3.03: a check-in goes with its person; as the buddy, a key holder or the on-call account the account is only forgotten (the names stay as text).
        if (Olympus_2.Data.Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'LoneWorkerCheckIns'") > 0)
        {
            Olympus_2.Data.Db.Execute(transaction, "DELETE FROM LoneWorkerCheckIns WHERE UserID = $id", ("$id", userId));
            Olympus_2.Data.Db.Execute(transaction, "UPDATE LoneWorkerCheckIns SET BuddyUserID = NULL WHERE BuddyUserID = $id", ("$id", userId));
        }

        if (Olympus_2.Data.Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SiteKeys'") > 0)
            Olympus_2.Data.Db.Execute(transaction, "UPDATE SiteKeys SET HolderUserID = NULL WHERE HolderUserID = $id", ("$id", userId));
        if (Olympus_2.Data.Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'OnCallRota'") > 0)
            Olympus_2.Data.Db.Execute(transaction, "UPDATE OnCallRota SET UserID = NULL WHERE UserID = $id", ("$id", userId));
        Olympus_2.Data.Db.Execute(transaction, "DELETE FROM Users WHERE ID = $id", ("$id", userId));
        // No foreign keys: the user's release pin goes in the same transaction (skipped before the suites are set up).
        ReleaseManager.DeletePin(transaction, userId.Value);
        ReleaseManager.DeleteNotice(transaction, userId.Value);
        ClientAccess.ForgetUser(transaction, userId);
        // Trainees it supervised have no supervisor now (D306): they test nothing until an administrator names another.
        Olympus_2.Data.Db.Execute(transaction, "UPDATE Users SET SupervisorID = NULL WHERE SupervisorID = $id", ("$id", userId));
        if (stored.Count > 0)
            Olympus_2.Models.Audit.AuditTrail.Record(transaction, "User", userId.Value.ToString(CultureInfo.InvariantCulture),
                Olympus_2.Models.Audit.AuditTrail.Deleted, "Username", stored[0].Username, null);
        transaction.Commit();
    }

    /// <summary>Tasks that refer to the account and are not archived yet. A database without calendar tables has none.</summary>
    private static long CalendarTaskCount(SqliteTransaction transaction, int? userId)
    {
        try
        {
            return CalendarTaskRepository.CountTasksBlockingUserDeletion(transaction, userId ?? 0);
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return 0;
        }
    }

    /// <summary>
    /// Administrators may update any account. Anyone else may update only their own profile, and not its
    /// username or access level. Nobody signed in (start-up, tests) is allowed.
    /// </summary>
    private static void EnsureCanUpdate(User user, User? stored)
    {
        if (GlobalConfig.currentUser is not { IsAdministrator: false } signedIn) return;
        if (signedIn.UserId != user.UserId)
            throw new UnauthorizedAccessException("Only an administrator can change other accounts.");
        if (stored is not null &&
            (!string.Equals(stored.Username, user.Username, StringComparison.Ordinal) || stored.AccessLevel != user.AccessLevel))
            throw new UnauthorizedAccessException("Only an administrator can change a username or access level.");
        if (stored is not null && stored.IsDailyQcTechnologist != user.IsDailyQcTechnologist)
            throw new UnauthorizedAccessException("Only an administrator can change whether an account can enter Daily QC.");
        if (stored is not null && SupervisorText(stored) != SupervisorText(user))
            throw new UnauthorizedAccessException("Only an administrator can change a trainee's supervisor.");
        if (stored is not null && DayText(stored.ActiveUntil) != DayText(user.ActiveUntil))
            throw new UnauthorizedAccessException("Only an administrator can change an account's access end date.");
        if (stored is not null && stored.IsSeniorReviewer != user.IsSeniorReviewer)
            throw new UnauthorizedAccessException("Only an administrator can mark a senior reviewer.");
    }

    // Compared against when the username doesn't exist (see Authenticate); made once, on first use.
    private static readonly Lazy<string> UnknownUserHash = new(() => PasswordHasher.Hash(Guid.NewGuid().ToString("N")));

    /// <summary>
    /// Stores a password the sync service has just accepted for this username as the account's local password (3b decision 2A:
    /// an account pulled to a joined installation has an unusable local password until its first online sign-in; a password
    /// changed on another computer is taken over the same way), so it can sign in offline afterwards. <c>Users.Password</c> is
    /// local only, so nothing is sent. The forced-change flag is left as it is. False when there is no such account here.
    /// </summary>
    internal static bool StoreServerVerifiedPassword(string username, string password, string? connectionString = null)
    {
        using var connection = connectionString is null ? Olympus_2.Data.Db.Open() : Olympus_2.Data.Db.Open(connectionString);
        var ids = Olympus_2.Data.Db.Query(connection, "SELECT ID FROM Users WHERE Username = $username", r => r.GetInt32(0),
            ("$username", username));
        if (ids.Count != 1) return false;
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        StorePassword(connection, ids[0], password, transaction);
        transaction.Commit();
        return true;
    }

    private static void StorePassword(SqliteConnection connection, int id, string password, SqliteTransaction? transaction)
    {
        // Db.Command does not name a transaction: this one runs with or without the caller's.
        using var command = Olympus_2.Data.Db.Command(connection, "UPDATE Users SET Password = $password WHERE ID = $id",
            ("$password", PasswordHasher.Hash(password)), ("$id", id));
        command.Transaction = transaction;
        command.ExecuteNonQuery();
    }

    /// <summary>Minimum password rules (kept simple; the old default account uses a 5-letter password).</summary>
    public static string? PasswordProblem(string? password) => password switch
    {
        null or "" => "Enter a password.",
        { Length: < 5 } => "Passwords need at least 5 characters.",
        _ when password.Trim() != password => "Passwords can't start or end with a space.",
        _ => null
    };

    private static void ValidatePassword(string? password)
    {
        if (PasswordProblem(password) is { } problem) throw new ArgumentException(problem);
    }

    private static void ValidateProfile(User user)
    {
        if (string.IsNullOrWhiteSpace(user.Username))
            throw new ArgumentException("Enter a username.");
        if (user.Username.Trim().Contains(' '))
            throw new ArgumentException("Usernames can't contain spaces.");
        if (string.IsNullOrWhiteSpace(user.FirstName) && string.IsNullOrWhiteSpace(user.LastName))
            throw new ArgumentException("Enter the person's name.");
        if (user.AccessLevel is null || AccessLevels.All.All(a => a.Key != user.AccessLevel))
            throw new ArgumentException("Choose an access level.");
    }

    private static void EnsureUniqueUsername(SqliteConnection connection, SqliteTransaction? transaction, string username, int? exceptId)
    {
        using var command = Olympus_2.Data.Db.Command(connection,
            "SELECT COUNT(*) FROM Users WHERE Username = $username COLLATE NOCASE AND ($id IS NULL OR ID <> $id)",
            ("$username", username.Trim()), ("$id", exceptId));
        command.Transaction = transaction;
        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
            throw new InvalidOperationException($"The username \"{username.Trim()}\" is already taken.");
    }

    private static bool IsLastAdministrator(SqliteConnection connection, int? userId, SqliteTransaction? transaction = null)
    {
        using var command = Olympus_2.Data.Db.Command(connection, """
                                                                  SELECT (SELECT AccessLevel FROM Users WHERE ID = $id) = $admin
                                                                     AND (SELECT COUNT(*) FROM Users WHERE AccessLevel = $admin) <= 1
                                                                  """, ("$id", userId), ("$admin", AccessLevels.Administrator));
        command.Transaction = transaction;
        return Convert.ToInt64(command.ExecuteScalar() ?? 0L, CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>The profile columns the insert and the update share; text through <c>NullIfBlank()</c> (blank is NULL, the rest trimmed).</summary>
    private static (string Name, object? Value)[] ProfileParameters(User user) =>
    [
        ("$username", user.Username!.Trim()), ("$level", user.AccessLevel ?? AccessLevels.Default),
        ("$first", user.FirstName.NullIfBlank()), ("$last", user.LastName.NullIfBlank()), ("$title", user.Title.NullIfBlank()), ("$role", user.Role.NullIfBlank()),
        ("$office", user.OfficeNumber.NullIfBlank()), ("$email", user.EMail.NullIfBlank()), ("$phone", user.PhoneNumber.NullIfBlank()),
        ("$qc", user.IsDailyQcTechnologist ? 1 : 0),   // only a client account is ever a site technologist (D305)
        ("$supervisor", user.IsTrainee ? user.SupervisorId : null),   // only a trainee has a supervisor (D306)
        ("$activeUntil", DayText(user.ActiveUntil)),   // ADM.10: the last day it may sign in
        ("$senior", user.IsSeniorReviewer ? 1 : 0),   // D326: only an account that may sign tests is a senior reviewer
        ("$area", AreaToStore(user))   // Q77: only a client account is limited to modalities
    ];

    /// <summary>The modalities of a limited client account by name, null for no limit.</summary>
    private static string? AreaAudit(User user) => ClientAccess.AreaOf(user) is null ? null : ClientAccess.AreaText(user);

    private static string? SupervisorText(User user) =>
        user.IsTrainee ? user.SupervisorId?.ToString(CultureInfo.InvariantCulture) : null;

    public const string SupervisorRefusal = "A trainee's supervisor must be another account with physicist rights (a physicist or an administrator).";

    /// <summary>A trainee's supervisor is another account that may sign tests (D306); read in the save's transaction.</summary>
    private static void EnsureValidSupervisor(SqliteTransaction transaction, User user)
    {
        if (!user.IsTrainee || user.SupervisorId is not { } supervisor) return;
        if (supervisor == user.UserId) throw new ArgumentException(SupervisorRefusal);
        var level = Olympus_2.Data.Db.Query(transaction, "SELECT AccessLevel FROM Users WHERE ID = $id", r => r.Int(0), ("$id", supervisor)).FirstOrDefault();
        if (!AccessLevels.CanUsePhysicistApplications(level)) throw new ArgumentException(SupervisorRefusal);
    }

    private static string YesNo(bool value) => value ? "Yes" : "No";

    private static User Read(SqliteDataReader r) => new()
    {
        UserId = r.GetInt32(0),
        Username = r.Str(1),
        FirstName = r.Str(2),
        LastName = r.Str(3),
        Title = r.Str(4),
        Role = r.Str(5),
        AccessLevel = r.IsDBNull(6) ? null : r.GetInt32(6),
        PasswordResetRequired = !r.IsDBNull(7) && r.GetInt32(7) != 0,
        AvatarPath = r.Str(8),
        AddressLine1 = r.Str(9),
        AddressLine2 = r.Str(10),
        City = r.Str(11),
        State = r.Str(12),
        ZIP = r.Str(13),
        OfficeNumber = r.Str(14),
        EMail = r.Str(15),
        PhoneNumber = r.Str(16),
        LastLogin = r.Date(17),
        CanEnterDailyQc = r.FieldCount > 18 && r.Bool(18) == true,
        SupervisorId = r.FieldCount > 19 ? r.Int(19) : null,
        SuspendedDate = r.FieldCount > 20 ? r.Date(20) : null,
        ActiveUntil = r.FieldCount > 21 ? r.Date(21) : null,
        SeniorReviewer = r.FieldCount > 22 && r.Bool(22) == true,
        PermissionOverrides = r.FieldCount > 23 ? r.Str(23) : null,
        ClientModalities = r.FieldCount > 24 ? r.Str(24) : null,
        ModalitiesRead = (true, r.FieldCount > 24 ? r.Str(24) : null)
    };

    /// <summary>
    /// The limit to store (Q77): null, which leaves the stored one, for another access level, and for a copy that still has the limit it was read
    /// with. An open editor, or the signed-in account's own profile, can be older than a limit that came with a sync.
    /// </summary>
    private static string? AreaToStore(User user) =>
        !ClientAccess.IsClient(user) || user.ModalitiesRead is { Known: true } read && read.Value == user.ClientModalities ? null : user.ClientModalities.NullIfBlank();

}
