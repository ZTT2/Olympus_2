using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Ask;

/// <summary>One of the whitelisted views a question may read: its name, its columns and the SQL that fills it from the real tables.</summary>
public sealed record AskView(string Name, string Description, string[] Columns, string FillSql);

/// <summary>A table the question's query returned.</summary>
public sealed record AskTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, bool Truncated);

/// <summary>A question turned into one query: the SQL, how it was written, and a note for the person (null when none).</summary>
public sealed record AskQuery(string Sql, bool WrittenByAi, string? Note);

/// <summary>
/// B5.29: ask any question of your data. A question becomes one read-only <c>SELECT</c> over a small set of whitelisted views
/// (<see cref="Views"/>), and the query is always shown with its result table. The views are not the real tables: they are copied
/// (only the columns listed, only for an account that may see them) into a private in-memory database that holds nothing else,
/// then the database is made read-only (<c>PRAGMA query_only</c>) before the query runs. So the query cannot name a password,
/// a price, a sync secret or any other table (they are not there), cannot write (the connection refuses), and cannot see a row
/// the account's role does not allow: staff only, and the money views are not offered at all.
/// The SQL may come from rules (<see cref="ByRules"/>) or from the Claude API; both go through <see cref="Check"/> first.
/// </summary>
public static class AskData
{
    public const int MaxRowsPerView = 20_000;
    public const int MaxResultRows = 500;

    /// <summary>The views, in the words a person says: a Units row is one unit with its site's name. Staff accounts only.</summary>
    public static IReadOnlyList<AskView> Views { get; } =
    [
        new("Sites", "client sites", ["Name", "Facility", "City", "State", "LastResult"],
            "SELECT SiteName, FacilityName, City, State, CurrentTestStatus FROM Sites WHERE MergedIntoID IS NULL AND ArchivedDate IS NULL"),
        new("Units", "imaging units (equipment) with their site", ["Site", "Modality", "Make", "Model", "SerialNumber", "Room", "Department", "LastTested", "LastResult", "ServiceStatus", "InstallDate", "RetiredDate", "TestIntervalMonths"],
            "SELECT s.SiteName, u.Modality, u.Make, u.Model, u.SerialNumber, u.Room, u.Department, u.LastTested, u.CurrentStatus, u.ServiceStatus, u.InstallDate, u.RetiredDate, u.TestIntervalMonths " +
            "FROM Units u JOIN Sites s ON s.ID = u.SiteID WHERE u.MergedIntoID IS NULL"),
        new("Tests", "performance tests (visits) done on units", ["Site", "SerialNumber", "Modality", "TestDate", "TestType", "Protocol", "Physicist", "Status", "OverallResult", "Signed"],
            "SELECT s.SiteName, u.SerialNumber, u.Modality, t.TestDate, t.TestType, t.ProtocolName, t.Physicist, t.Status, t.OverallResult, CASE WHEN t.SignedDate IS NULL THEN 0 ELSE 1 END " +
            "FROM TestSessions t JOIN Units u ON u.ID = t.UnitID JOIN Sites s ON s.ID = u.SiteID"),
        new("FollowUps", "follow-ups raised by tests", ["Site", "SerialNumber", "TestName", "Severity", "OpenedDate", "DueDate", "ResolvedDate", "Responsible", "IsOpen"],
            "SELECT s.SiteName, u.SerialNumber, i.TestName, i.Severity, i.OpenedDate, i.DueDate, i.ResolvedDate, i.Responsible, CASE WHEN i.ResolvedDate IS NULL THEN 1 ELSE 0 END " +
            "FROM TestIssues i LEFT JOIN TestSessions t ON t.ID = i.SessionID JOIN Units u ON u.ID = COALESCE(i.UnitID, t.UnitID) JOIN Sites s ON s.ID = u.SiteID"),
        new("ServiceCalls", "vendor service calls", ["Site", "SerialNumber", "OpenedDate", "ClosedDate", "Vendor", "Description"],
            "SELECT s.SiteName, u.SerialNumber, c.OpenedDate, c.ClosedDate, c.Vendor, c.Description FROM ServiceCalls c JOIN Units u ON u.ID = c.UnitID JOIN Sites s ON s.ID = u.SiteID")
    ];

    /// <summary>Who may ask: staff. A client, a trainee or nobody gets no views.</summary>
    public static bool MayAsk(int? accessLevel) => accessLevel is AccessLevels.Administrator or AccessLevels.Physicist;

    /// <summary>The views as text for a reader (rules or Claude) to write against: names and columns, no data.</summary>
    public static string SchemaText() => string.Join("\n", Views.Select(v => $"{v.Name}({string.Join(", ", v.Columns)}) -- {v.Description}"));

    // ------------------------------------------------------------------ the query check

    private static readonly Regex Forbidden = new(
        @"\b(attach|detach|pragma\w*|insert|update|delete|drop|create|alter|replace|vacuum|reindex|analyze|savepoint|release|begin|commit|rollback|load_extension|readfile|writefile|edit|zipfile|fts3_tokenizer|sqlite_\w+|randomblob|zeroblob)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Why <paramref name="sql"/> is not one plain read of the views, or null when it is. One statement; it starts with SELECT or WITH;
    /// no comments, no semicolon inside, none of the words that write, attach or load, and no PRAGMA (the statement or a <c>pragma_*</c> table function). The copy holds only the views, and its connection
    /// is read-only: that is the real guard. This check keeps the shown query plain and turns a refused word into a clear message.
    /// </summary>
    public static string? Check(string? sql)
    {
        var text = (sql ?? string.Empty).Trim().TrimEnd(';').Trim();
        if (text.Length == 0) return "There is no query.";
        if (text.Length > 4000) return "The query is too long.";
        if (text.Contains(';') || text.Contains("--", StringComparison.Ordinal) || text.Contains("/*", StringComparison.Ordinal)) return "Only one plain query is allowed (no semicolons or comments).";
        if (!Regex.IsMatch(text, @"^(select|with)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return "Only a SELECT query is allowed.";
        var outsideStrings = Regex.Replace(text, @"'(?:[^']|'')*'", "''");
        if (Forbidden.Match(outsideStrings) is { Success: true } bad) return $"The word \"{bad.Value}\" is not allowed.";
        return null;
    }

    // ------------------------------------------------------------------ running it

    /// <summary>
    /// Copies the views for <paramref name="accessLevel"/> from the open database into a new in-memory database, makes it read-only and
    /// returns it. The caller disposes it.
    /// </summary>
    public static SqliteConnection OpenReadOnlyCopy(SqliteConnection source, int? accessLevel)
    {
        if (!MayAsk(accessLevel)) throw new UnauthorizedAccessException("Only staff accounts can ask questions of the data.");
        var memory = new SqliteConnection("Data Source=:memory:");
        memory.Open();
        try
        {
            foreach (var view in Views)
            {
                Db.Execute(memory, $"CREATE TABLE {view.Name} ({string.Join(", ", view.Columns.Select(c => c + " NUMERIC"))})");
                using var read = source.CreateCommand();
                read.CommandText = view.FillSql + $" LIMIT {MaxRowsPerView}";
                using var reader = read.ExecuteReader();
                using var transaction = Db.BeginWrite(memory);
                using var insert = memory.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = $"INSERT INTO {view.Name} VALUES ({string.Join(", ", view.Columns.Select((_, i) => "$p" + i))})";
                var parameters = view.Columns.Select((_, i) => insert.Parameters.Add("$p" + i, SqliteType.Text)).ToArray();
                while (reader.Read())
                {
                    for (var i = 0; i < parameters.Length; i++) parameters[i].Value = reader.IsDBNull(i) ? DBNull.Value : reader.GetValue(i);
                    insert.ExecuteNonQuery();
                }

                transaction.Commit();
            }

            Db.Execute(memory, "PRAGMA query_only = ON");   // from here on the connection refuses every write
            return memory;
        }
        catch
        {
            memory.Dispose();
            throw;
        }
    }

    /// <summary>Runs a checked query on the read-only copy; at most <see cref="MaxResultRows"/> rows.</summary>
    /// <exception cref="InvalidOperationException">The query is refused or fails (the message says why, in words).</exception>
    public static AskTable Run(SqliteConnection readOnlyCopy, string sql)
    {
        if (Check(sql) is { } problem) throw new InvalidOperationException(problem);
        try
        {
            using var command = readOnlyCopy.CreateCommand();
            command.CommandText = $"SELECT * FROM ({sql.Trim().TrimEnd(';')}) LIMIT {MaxResultRows + 1}";
            // CommandTimeout does nothing for SQLite's own work, so a timer asks SQLite to stop the statement (sqlite3_interrupt).
            using var stopper = new Timer(_ => Stop(readOnlyCopy), null, QueryTimeout, Timeout.InfiniteTimeSpan);
            using var reader = command.ExecuteReader();
            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
            var rows = new List<IReadOnlyList<string>>();
            while (reader.Read())
            {
                rows.Add(Enumerable.Range(0, reader.FieldCount)
                    .Select(i => reader.IsDBNull(i) ? string.Empty : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? string.Empty).ToList());
            }

            var truncated = rows.Count > MaxResultRows;
            return new AskTable(columns, truncated ? rows.Take(MaxResultRows).ToList() : rows, truncated);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 9)
        {
            throw new InvalidOperationException($"The query took longer than {QueryTimeout.TotalSeconds:0} seconds and was stopped. Ask for less, or narrow it down.", e);
        }
        catch (SqliteException e)
        {
            throw new InvalidOperationException("The query did not run: " + e.Message, e);
        }
    }

    /// <summary>How long a query may run before it is stopped.</summary>
    internal static TimeSpan QueryTimeout { get; set; } = TimeSpan.FromSeconds(10);

    private static void Stop(SqliteConnection connection)
    {
        try
        {
            if (connection.Handle is { IsInvalid: false } handle) SQLitePCL.raw.sqlite3_interrupt(handle);
        }
        catch (ObjectDisposedException)
        {
            // the query ended and the connection was closed first
        }
    }

    /// <summary>Opens the copy for <paramref name="accessLevel"/>, runs the query and closes it again.</summary>
    public static AskTable Run(string connectionString, int? accessLevel, string sql)
    {
        if (Check(sql) is { } problem) throw new InvalidOperationException(problem);
        using var source = Db.Open(connectionString);
        using var copy = OpenReadOnlyCopy(source, accessLevel);
        return Run(copy, sql);
    }

    // ------------------------------------------------------------------ rules (no AI)

    private static readonly (string Word, string Like)[] ModalityWords =
    [
        ("ct", "CT"), ("mri", "MR"), ("mr", "MR"), ("mammo", "Mammo"), ("mammography", "Mammo"), ("fluoro", "Fluoro"), ("fluoroscopy", "Fluoro"),
        ("ultrasound", "Ultrasound"), ("dental", "Dental"), ("x-ray", "X-Ray"), ("xray", "X-Ray"), ("radiography", "X-Ray"), ("nuclear", "Nuclear"),
        ("pet", "PET"), ("dexa", "Bone"), ("dxa", "Bone")
    ];

    private static readonly string[] GroupWords = ["site", "modality", "make", "model", "physicist", "type", "result", "year", "vendor", "severity", "department"];

    /// <summary>
    /// A small grammar: <c>[how many | count | list] [modality] [units | sites | tests | follow-ups | service calls] [open | failed | signed | overdue] [at SITE] [in YEAR] [by site | modality | make | physicist | …]</c>.
    /// Null when the question names none of the views. A fixed list of shapes: it never writes anything it was not given a word for.
    /// </summary>
    public static AskQuery? ByRules(string? question)
    {
        var q = " " + Regex.Replace((question ?? string.Empty).ToLowerInvariant().Replace("follow-ups", "followups").Replace("follow ups", "followups").Replace("service calls", "servicecalls"), @"[^a-z0-9\-' ]", " ") + " ";
        string? view = null;
        foreach (var (word, name) in new[] { (" followups ", "FollowUps"), (" followup ", "FollowUps"), (" servicecalls ", "ServiceCalls"), (" servicecall ", "ServiceCalls"),
                     (" tests ", "Tests"), (" test ", "Tests"), (" visits ", "Tests"), (" units ", "Units"), (" unit ", "Units"), (" machines ", "Units"),
                     (" equipment ", "Units"), (" sites ", "Sites"), (" site ", "Sites"), (" clients ", "Sites") })
            if (q.Contains(word, StringComparison.Ordinal)) { view = name; break; }
        // "sites" can also be the grouping ("units per site"): the first view word wins, so look for a better one first.
        if (view == "Sites" && (q.Contains(" units ", StringComparison.Ordinal) || q.Contains(" tests ", StringComparison.Ordinal) || q.Contains(" followups ", StringComparison.Ordinal)))
            view = q.Contains(" units ", StringComparison.Ordinal) ? "Units" : q.Contains(" tests ", StringComparison.Ordinal) ? "Tests" : "FollowUps";
        if (view is null) return null;
        var def = Views.First(v => v.Name == view);

        var where = new List<string>();
        string Literal(string text) => "'" + text.Replace("'", "''") + "'";
        if (def.Columns.Contains("Modality"))
            foreach (var (word, like) in ModalityWords)
                if (q.Contains(" " + word + " ", StringComparison.Ordinal)) { where.Add($"Modality LIKE {Literal("%" + like + "%")}"); break; }
        if (view == "FollowUps" && (q.Contains(" open ", StringComparison.Ordinal) || q.Contains(" unresolved ", StringComparison.Ordinal))) where.Add("IsOpen = 1");
        if (view == "Tests" && (q.Contains(" failed ", StringComparison.Ordinal) || q.Contains(" fail ", StringComparison.Ordinal) || q.Contains(" failing ", StringComparison.Ordinal))) where.Add("OverallResult LIKE 'Fail%'");
        if (view == "Tests" && q.Contains(" signed ", StringComparison.Ordinal)) where.Add("Signed = 1");
        if (view == "Units" && q.Contains(" retired ", StringComparison.Ordinal)) where.Add("RetiredDate IS NOT NULL");
        if (view == "Units" && q.Contains(" never tested ", StringComparison.Ordinal)) where.Add("LastTested IS NULL");
        if (view == "ServiceCalls" && q.Contains(" open ", StringComparison.Ordinal)) where.Add("ClosedDate IS NULL");
        if (Regex.Match(q, @"\bat ([a-z0-9' \-]+?)(?= in \d{4}| by | per | with | that | which |\s*$)") is { Success: true } at && def.Columns.Contains("Site") && at.Groups[1].Value.Trim() is { Length: > 1 } site
            && site is not ("the" or "each" or "every" or "all"))
            where.Add($"Site LIKE {Literal("%" + site.Trim() + "%")}");
        var yearColumn = view switch { "Tests" => "TestDate", "FollowUps" => "OpenedDate", "ServiceCalls" => "OpenedDate", "Units" => "InstallDate", _ => null };
        if (yearColumn is not null && Regex.Match(q, @"\b(?:in|during|from) (\d{4})\b") is { Success: true } year) where.Add($"{yearColumn} LIKE '{year.Groups[1].Value}%'");

        string? group = null;
        if (Regex.Match(q, @"\b(?:by|per|for each|each|grouped by) (" + string.Join('|', GroupWords) + @")\b") is { Success: true } g)
            group = g.Groups[1].Value switch
            {
                "type" => def.Columns.Contains("TestType") ? "TestType" : def.Columns.Contains("Modality") ? "Modality" : null,
                "result" => def.Columns.Contains("OverallResult") ? "OverallResult" : def.Columns.Contains("LastResult") ? "LastResult" : null,
                "year" => yearColumn is null ? null : $"substr({yearColumn}, 1, 4)",
                "site" => def.Columns.Contains("Site") ? "Site" : view == "Sites" ? "Name" : null,
                var c => def.Columns.FirstOrDefault(col => string.Equals(col, c, StringComparison.OrdinalIgnoreCase))
            };
        var counting = q.Contains(" how many ", StringComparison.Ordinal) || q.Contains(" count ", StringComparison.Ordinal) || q.Contains(" number of ", StringComparison.Ordinal);

        var sb = new StringBuilder();
        if (group is not null) sb.Append($"SELECT {group} AS {(group.StartsWith("substr", StringComparison.Ordinal) ? "Year" : group)}, COUNT(*) AS Count FROM {view}");
        else if (counting) sb.Append($"SELECT COUNT(*) AS Count FROM {view}");
        else sb.Append($"SELECT * FROM {view}");
        if (where.Count > 0) sb.Append(" WHERE ").Append(string.Join(" AND ", where));
        if (group is not null) sb.Append($" GROUP BY 1 ORDER BY 2 DESC");
        return new AskQuery(sb.ToString(), false, null);
    }
}
