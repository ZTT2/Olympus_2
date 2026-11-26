using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
/// Fills a test database with a practice-sized data set for timing checks: by default 300 sites, 3,000 units,
/// 30,000 complete test sessions (dated over the last ten years) and 600,000 test results, plus a few hundred
/// open follow-ups. Plain SQL in one transaction with reused commands, so it takes seconds.
/// </summary>
public static partial class StressData
{
    private static readonly string[] States = { "Alaska", "Oregon", "Washington", "Idaho", "Montana", "Utah", "Nevada", "Ohio" };
    private static readonly string[] Makes = { "Siemens", "GE", "Philips", "Canon", "Hologic", "Fujifilm" };

    public static void Fill(TestDatabase db, int sites = 300, int unitsPerSite = 10, int sessionsPerUnit = 10)
    {
        const int resultsPerSession = 20;
        var random = new Random(12345);
        var today = DateTime.Today;
        var now = DateTime.Now.ToString("O", CultureInfo.InvariantCulture);

        using var connection = db.Open();
        using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA synchronous = OFF";
            pragma.ExecuteNonQuery();
        }

        using var transaction = connection.BeginTransaction();

        using var siteCmd = Prepare(connection, transaction, """
            INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode)
            VALUES ($facility, $site, $address, $city, $state, $zip, $code); SELECT last_insert_rowid();
            """, "$facility", "$site", "$address", "$city", "$state", "$zip", "$code");
        using var unitCmd = Prepare(connection, transaction, """
            INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, Room, Department)
            VALUES ($site, $modality, $make, $model, $serial, $room, 'Radiology'); SELECT last_insert_rowid();
            """, "$site", "$modality", "$make", "$model", "$serial", "$room");
        using var sessionCmd = Prepare(connection, transaction, """
            INSERT INTO TestSessions (UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status,
                                      OverallResult, CreatedDate, ModifiedDate)
            VALUES ($unit, $type, 'Stress protocol', 1, $date, 'Annual', 'Test Physicist', $status, $result, $now, $now);
            SELECT last_insert_rowid();
            """, "$unit", "$type", "$date", "$status", "$result", "$now");
        using var resultCmd = Prepare(connection, transaction, """
            INSERT INTO TestResults (SessionID, TestID, TestName, Section, Method, ResultValue, ResultUnit, Decimals, Status,
                                     LimitMin, LimitMax, SortOrder)
            VALUES ($session, $testId, $testName, 'Stress', 'value', $value, 'mGy', 2, $status, 0, 100, $order)
            """, "$session", "$testId", "$testName", "$value", "$status", "$order");
        using var lastTestedCmd = Prepare(connection, transaction,
            "UPDATE Units SET LastTested = $date, CurrentStatus = $result WHERE ID = $unit", "$date", "$result", "$unit");
        using var issueCmd = Prepare(connection, transaction, """
            INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate)
            VALUES ($session, $testId, $testName, 'Major', $opened)
            """, "$session", "$testId", "$testName", "$opened");

        var unitNumber = 0;
        var issues = 0;
        for (var s = 0; s < sites; s++)
        {
            var siteNumber = s + 1;
            Set(siteCmd, "$facility", $"Stress Health {siteNumber / 5}");
            Set(siteCmd, "$site", $"Stress Site {siteNumber}");
            Set(siteCmd, "$address", $"{siteNumber} Main St");
            Set(siteCmd, "$city", $"City {siteNumber % 40}");
            Set(siteCmd, "$state", States[s % States.Length]);
            Set(siteCmd, "$zip", (10000 + siteNumber).ToString(CultureInfo.InvariantCulture));
            Set(siteCmd, "$code", $"S{siteNumber}");
            var siteId = Convert.ToInt64(siteCmd.ExecuteScalar(), CultureInfo.InvariantCulture);

            for (var u = 0; u < unitsPerSite; u++)
            {
                unitNumber++;
                var modality = Modalities.All[unitNumber % Modalities.All.Length];
                Set(unitCmd, "$site", siteId.ToString(CultureInfo.InvariantCulture));
                Set(unitCmd, "$modality", modality);
                Set(unitCmd, "$make", Makes[unitNumber % Makes.Length]);
                Set(unitCmd, "$model", $"Model {unitNumber % 25}");
                Set(unitCmd, "$serial", $"STRESS-{unitNumber:D6}");
                Set(unitCmd, "$room", (u + 1).ToString(CultureInfo.InvariantCulture));
                var unitId = Convert.ToInt64(unitCmd.ExecuteScalar(), CultureInfo.InvariantCulture);

                DateTime newest = DateTime.MinValue;
                for (var t = 0; t < sessionsPerUnit; t++)
                {
                    var date = today.AddDays(-random.Next(0, 3650));
                    if (date > newest) newest = date;
                    var fail = random.Next(0, 20) == 0;
                    Set(sessionCmd, "$unit", unitId);
                    Set(sessionCmd, "$type", modality);
                    Set(sessionCmd, "$date", date.ToString("O", CultureInfo.InvariantCulture));
                    Set(sessionCmd, "$status", TestSession.Complete);
                    Set(sessionCmd, "$result", fail ? "Fail" : "Pass");
                    Set(sessionCmd, "$now", now);
                    var sessionId = Convert.ToInt64(sessionCmd.ExecuteScalar(), CultureInfo.InvariantCulture);

                    for (var r = 0; r < resultsPerSession; r++)
                    {
                        var failed = fail && r == 0;
                        Set(resultCmd, "$session", sessionId);
                        Set(resultCmd, "$testId", $"stress.{r}");
                        Set(resultCmd, "$testName", $"Stress test {r}");
                        Set(resultCmd, "$value", failed ? 150.0 : random.NextDouble() * 90);
                        Set(resultCmd, "$status", failed ? "Fail" : "Pass");
                        Set(resultCmd, "$order", r);
                        resultCmd.ExecuteNonQuery();
                    }

                    // A few hundred open follow-ups, one per failed session (until 400).
                    if (fail && issues < 400)
                    {
                        Set(issueCmd, "$session", sessionId);
                        Set(issueCmd, "$testId", "stress.0");
                        Set(issueCmd, "$testName", "Stress test 0");
                        Set(issueCmd, "$opened", date.ToString("O", CultureInfo.InvariantCulture));
                        issueCmd.ExecuteNonQuery();
                        issues++;
                    }
                }

                if (sessionsPerUnit > 0)
                {
                    Set(lastTestedCmd, "$date", newest.ToString("O", CultureInfo.InvariantCulture));
                    Set(lastTestedCmd, "$result", "Pass");
                    Set(lastTestedCmd, "$unit", unitId);
                    lastTestedCmd.ExecuteNonQuery();
                }
            }
        }

        transaction.Commit();
    }

    private static SqliteCommand Prepare(SqliteConnection connection, SqliteTransaction transaction, string sql, params string[] names)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var name in names) command.Parameters.Add(new SqliteParameter(name, null));
        command.Prepare();
        return command;
    }

    private static void Set(SqliteCommand command, string name, object value) => command.Parameters[name].Value = value;
}
