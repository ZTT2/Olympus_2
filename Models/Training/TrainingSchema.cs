using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Training;

/// <summary>
/// The tables of the Sim Physics training bench, created by <see cref="DatabaseSchema.EnsureCreated(bool)"/> before the sync schema
/// step (additive and idempotent). All four are synced (group B, staff only: client accounts never open Sim Physics):
/// <c>TrainingCases</c> (cases made with the case builder, SPH.15), <c>TrainingDrillResults</c> and <c>TrainingSignOffs</c> (the
/// competency list, SPH.10) and <c>TrainingFlashcards</c> (an account's flashcard boxes, SPH.11). Each table is read and written only
/// by its manager in this folder. The sync service checks every pushed sign-off, drill result and flashcard row
/// (<c>TrainingWrites</c>): a trainee pushes only its own drill results and flashcards; a sign-off is added only.
/// </summary>
public static class TrainingSchema
{
    public static void CreateTables()
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS TrainingCases (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Title  TEXT NOT NULL,
                          Modality  TEXT NOT NULL,
                          UnitLabel  TEXT,
                          PhantomLabel  TEXT,
                          ServiceLog  TEXT,
                          QcNumbers  TEXT,
                          Symptom  TEXT,
                          Causes  TEXT NOT NULL,
                          Answer  TEXT NOT NULL,
                          Explanation  TEXT,
                          Artifact  TEXT NOT NULL,
                          Strength  REAL NOT NULL,
                          Part  TEXT NOT NULL,
                          Hints  TEXT,
                          CreatedBy  TEXT,
                          CreatedAt  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      CREATE TABLE IF NOT EXISTS TrainingDrillResults (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          UserID  INTEGER NOT NULL,
                          Competency  TEXT NOT NULL,
                          Drill  TEXT NOT NULL,
                          Score  REAL NOT NULL,
                          Passed  INTEGER NOT NULL,
                          TakenAt  TEXT NOT NULL);
                      CREATE INDEX IF NOT EXISTS IX_TrainingDrillResults_User ON TrainingDrillResults(UserID, Competency);
                      CREATE TABLE IF NOT EXISTS TrainingSignOffs (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          UserID  INTEGER NOT NULL,
                          Competency  TEXT NOT NULL,
                          SignedByUserID  INTEGER,
                          SignedBy  TEXT NOT NULL,
                          SignedAt  TEXT NOT NULL,
                          Note  TEXT);
                      CREATE INDEX IF NOT EXISTS IX_TrainingSignOffs_User ON TrainingSignOffs(UserID, Competency);
                      CREATE TABLE IF NOT EXISTS TrainingFlashcards (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          UserID  INTEGER NOT NULL,
                          CardKey  TEXT NOT NULL,
                          Box  INTEGER NOT NULL,
                          DueAt  TEXT NOT NULL,
                          AnsweredAt  TEXT NOT NULL);
                      CREATE INDEX IF NOT EXISTS IX_TrainingFlashcards_User ON TrainingFlashcards(UserID, CardKey);
                      """);
    }

    /// <summary>
    /// Removes an account's training rows when it is deleted (<see cref="UserManager.DeleteUser"/>): its drill results, sign-offs and
    /// flashcards; sign-offs it gave to others keep the signer's name and lose the account link.
    /// </summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId)
    {
        if (!Db.TableExists(transaction.Connection!, "TrainingSignOffs")) return;
        Db.Execute(transaction, "DELETE FROM TrainingDrillResults WHERE UserID = $id", ("$id", userId));
        Db.Execute(transaction, "DELETE FROM TrainingSignOffs WHERE UserID = $id", ("$id", userId));
        Db.Execute(transaction, "DELETE FROM TrainingFlashcards WHERE UserID = $id", ("$id", userId));
        Db.Execute(transaction, "UPDATE TrainingSignOffs SET SignedByUserID = NULL WHERE SignedByUserID = $id", ("$id", userId));
    }
}
