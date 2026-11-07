using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Data;

/// <summary>
/// Creates and upgrades the database in one place. Safe to run at every start-up: tables are created
/// only when missing, columns added by later versions are added to older databases, and data
/// conversions only touch rows that still need them.
/// </summary>
public static class DatabaseSchema
{
    private const string SitesSql = """
                                    CREATE TABLE IF NOT EXISTS Sites (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        FacilityName  TEXT NOT NULL,
                                        SiteName  TEXT NOT NULL,
                                        AddressLine1  TEXT NOT NULL,
                                        AddressLine2  TEXT,
                                        City  TEXT NOT NULL,
                                        State  TEXT NOT NULL,
                                        ZIP  TEXT NOT NULL,
                                        Photopath TEXT,
                                        Shortcode TEXT NOT NULL,
                                        CurrentTestStatus TEXT,
                                        Owner  TEXT);
                                    """;

    private const string UnitsSql = """
                                    CREATE TABLE IF NOT EXISTS Units (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        SiteID  TEXT NOT NULL,
                                        Modality  TEXT NOT NULL,
                                        Make  TEXT NOT NULL,
                                        Model  TEXT NOT NULL,
                                        SerialNumber  TEXT NOT NULL,
                                        ModelNumber  TEXT,
                                        LocalID  TEXT,
                                        Department TEXT,
                                        Photopath  TEXT,
                                        Room TEXT,
                                        LastTested DATETIME,
                                        CurrentStatus TEXT,
                                        Notes TEXT,
                                        Owner  TEXT,
                                        ReferenceModelID INTEGER,
                                        TestIntervalMonths INTEGER);
                                    """;

    private const string UsersSql = """
                                    CREATE TABLE IF NOT EXISTS Users (
                                        ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                        FirstName  TEXT,
                                        LastName  TEXT,
                                        Username  TEXT NOT NULL,
                                        Password  TEXT NOT NULL,
                                        PasswordResetFlag INTEGER NOT NULL,
                                        AccessLevel INTEGER NOT NULL,
                                        Title  TEXT,
                                        Role  TEXT,
                                        Photopath  TEXT,
                                        AddressLine1 TEXT,
                                        AddressLine2  TEXT,
                                        City TEXT,
                                        State DATETIME,
                                        ZIP TEXT ,
                                        OfficeNumber TEXT,
                                        Email  TEXT,
                                        Phone  TEXT,
                                        LastLoggedIn DATETIME);
                                    """;

    private const string IndexesSql = """
                                      CREATE INDEX IF NOT EXISTS IX_Units_Site ON Units(SiteID);
                                      CREATE INDEX IF NOT EXISTS IX_Units_Reference ON Units(ReferenceModelID);
                                      """;

    /// <summary>Creates missing tables, applies upgrades and seeds the default administrator.</summary>
    public static void EnsureCreated()
    {
        using (var connection = Db.Open())
        {
            Db.Execute(connection, SitesSql);
            Db.Execute(connection, UnitsSql);
            Db.Execute(connection, UsersSql);

            // Added after the first release: the reference model (Resources page) a unit is an instance of.
            if (!Db.HasColumn(connection, "Units", "ReferenceModelID"))
                Db.Execute(connection, "ALTER TABLE Units ADD COLUMN ReferenceModelID INTEGER");
            Db.Execute(connection, IndexesSql);

            SeedDefaultAdministrator(connection);
        }

        // Databases from earlier builds stored passwords as entered: hash them (a no-op once done).
        new UserManager().UpgradeStoredPasswords();

        new ShieldingManager().CreateTables();
        new ReferenceDataManager().CreateTables();
        new ClientAccess().CreateTables();
        new UnitReportManager().CreateTables();
        TestManager.CreateTables();
        TestSchedule.CreateTables();
        InstrumentManager.CreateTables();

        LinkUnitsToReferenceModels();
    }

    /// <summary>
    /// Links units that aren't linked yet to the reference model with the same make and model
    /// (units created before the link existed, or before their model was added to Resources).
    /// </summary>
    public static int LinkUnitsToReferenceModels()
    {
        using var connection = Db.Open();
        return Db.Execute(connection, """
                                      UPDATE Units SET ReferenceModelID = (
                                          SELECT r.ID FROM ReferenceUnitModels r
                                          WHERE TRIM(r.Make) = TRIM(Units.Make) COLLATE NOCASE
                                            AND TRIM(r.Model) = TRIM(Units.Model) COLLATE NOCASE
                                          ORDER BY r.ID LIMIT 1)
                                      WHERE ReferenceModelID IS NULL
                                        AND EXISTS (SELECT 1 FROM ReferenceUnitModels r
                                                    WHERE TRIM(r.Make) = TRIM(Units.Make) COLLATE NOCASE
                                                      AND TRIM(r.Model) = TRIM(Units.Model) COLLATE NOCASE)
                                      """);
    }

    /// <summary>
    /// A fresh database needs the default administrator so someone can sign in. Its password is stored
    /// hashed, and the flag makes whoever signs in first choose a new one. (Checked first so the slow
    /// hash is only computed when the account is actually created.)
    /// </summary>
    private static void SeedDefaultAdministrator(SqliteConnection connection)
    {
        if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM Users WHERE Username = $u",
                ("$u", EquipmentManager.DefaultAdminUsername)) > 0)
            return;

        Db.Execute(connection, """
                               INSERT INTO Users (FirstName, LastName, Username, Password, PasswordResetFlag, AccessLevel)
                               VALUES ('System', 'Administrator Account', $u, $p, 1, 0)
                               """,
            ("$u", EquipmentManager.DefaultAdminUsername),
            ("$p", PasswordHasher.Hash(EquipmentManager.DefaultAdminPassword)));
    }

    /// <summary>True when the error is SQLite's "no such table" (an older database being cleaned up).</summary>
    public static bool IsMissingTable(Exception e) =>
        e is SqliteException && e.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase);
}
