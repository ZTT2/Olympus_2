using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Boards;

/// <summary>
/// A task template (BRD.03): a named start for a new calendar task, with its kind, description, checklist, estimate and labels,
/// so visits of one type look the same whoever plans them. <see cref="Id"/> 0 = a starter template (built in, not stored).
/// </summary>
public sealed record TaskTemplate(int Id, string Name, TaskKind Kind, string? Description, string? Checklist, double? EstimateHours, string? Labels)
{
    public bool IsStarter => Id == 0;

    /// <summary>A new task from the template: kind, name, description, checklist (none ticked), estimate and labels.</summary>
    public void ApplyTo(CalendarTask task)
    {
        task.Kind = Kind;
        task.Name = Name;
        task.Description = Description;
        task.Checklist = TaskChecklist.Reset(Checklist);
        task.EstimateHours = EstimateHours;
        task.Labels = Labels;
    }

    /// <summary>A template made from <paramref name="task"/> (its name, kind and planning fields; no dates, people or units).</summary>
    public static TaskTemplate From(CalendarTask task) =>
        new(0, task.Name.Trim(), task.Kind, task.Description, TaskChecklist.Reset(task.Checklist), task.EstimateHours, task.Labels);
}

/// <summary>
/// Storage of task templates: table <c>TaskTemplates</c> (synced, staff only; created by <see cref="CalendarTaskRepository.EnsureTables"/>),
/// one row per name (saving a template with a name in use replaces it). The starter templates show until one is saved with their name.
/// </summary>
public static class TaskTemplates
{
    public const string Table = "TaskTemplates";
    public const string Entity = "TaskTemplate";

    /// <summary>Templates every database offers, not stored: a saved template of the same name takes the place of one.</summary>
    public static IReadOnlyList<TaskTemplate> Starters { get; } = new[]
    {
        new TaskTemplate(0, "Annual CT survey", TaskKind.Visit, "Annual physics survey of the site's CT units.",
            "[ ] Book the visit with the site\n[ ] Check the kit calibration\n[ ] Dose and image quality tests\n[ ] Draft the report\n[ ] Send the report",
            6, null),
        new TaskTemplate(0, "MR ACR check", TaskKind.Visit, "ACR phantom tests of the site's MR units.",
            "[ ] Book the scanner time\n[ ] Take the ACR phantom\n[ ] Run the ACR series\n[ ] Analyse the images\n[ ] Draft the report",
            4, null),
        new TaskTemplate(0, "Retest after service", TaskKind.Retest, "Retest the unit after the service visit.",
            "[ ] Confirm the service is finished\n[ ] Retest the failed items\n[ ] Close the follow-up", 2, null),
    };

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TaskTemplates (
                                   ID             INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name           TEXT NOT NULL,
                                   Kind           TEXT,
                                   Description    TEXT,
                                   Checklist      TEXT,
                                   EstimateHours  REAL,
                                   Labels         TEXT,
                                   CreatedByUserID INTEGER,
                                   ModifiedAt     TEXT);
                               """);
    }

    /// <summary>The saved templates and the starters not replaced by one, in name order.</summary>
    public static List<TaskTemplate> GetAll()
    {
        var saved = Db.Query("SELECT ID, Name, Kind, Description, Checklist, EstimateHours, Labels FROM TaskTemplates",
            r => new TaskTemplate(r.GetInt32(0), r.GetString(1), TaskKinds.Parse(r.Str(2)), r.Str(3), r.Str(4),
                r.IsDBNull(5) ? null : r.GetDouble(5), r.Str(6)));
        return saved.Concat(Starters.Where(s => saved.All(t => !t.Name.Equals(s.Name, StringComparison.CurrentCultureIgnoreCase))))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Saves <paramref name="template"/> under its name (replacing a template of that name). Returns its ID.</summary>
    public static int Save(TaskTemplate template, User actor)
    {
        if (!ClientAccess.CanEdit(actor)) throw new UnauthorizedAccessException("Your account can't save task templates.");
        var name = template.Name.Trim();
        if (name.Length == 0) throw new ArgumentException("Give the template a name.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, "SELECT ID FROM TaskTemplates WHERE Name = $n COLLATE NOCASE", r => r.GetInt32(0), ("$n", name));
        var at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        (string, object?)[] values =
        {
            ("$n", name), ("$k", TaskKinds.Store(template.Kind)), ("$d", template.Description), ("$c", template.Checklist),
            ("$e", template.EstimateHours), ("$l", template.Labels), ("$by", actor.UserId), ("$at", at)
        };
        int id;
        if (existing.Count > 0)
        {
            id = existing[0];
            Db.Execute(transaction, "UPDATE TaskTemplates SET Name = $n, Kind = $k, Description = $d, Checklist = $c, EstimateHours = $e, Labels = $l, ModifiedAt = $at WHERE ID = $id",
                values.Append(("$id", (object?)id)).ToArray());
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Template", null, name);
        }
        else
        {
            id = (int)Db.Insert(transaction, "INSERT INTO TaskTemplates (Name, Kind, Description, Checklist, EstimateHours, Labels, CreatedByUserID, ModifiedAt) VALUES ($n, $k, $d, $c, $e, $l, $by, $at)",
                values);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null, name);
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Removes a saved template (administrators).</summary>
    public static void Delete(int id, User actor)
    {
        if (!actor.IsAdministrator) throw new UnauthorizedAccessException("Only an administrator can remove a task template.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var name = Db.Query(transaction, "SELECT Name FROM TaskTemplates WHERE ID = $id", r => r.GetString(0), ("$id", id)).FirstOrDefault();
        if (name is null) return;
        Db.Execute(transaction, "DELETE FROM TaskTemplates WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, null, name, null);
        transaction.Commit();
    }
}
