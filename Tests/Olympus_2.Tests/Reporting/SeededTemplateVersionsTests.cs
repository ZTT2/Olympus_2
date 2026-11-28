using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Tests.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// WP-34a characterisation: every template version the seeded database holds still reads, its stored hash is the hash of
/// what is read, the hash is the one pinned here, and the validator finds no property or placement problem in it.
/// </summary>
public sealed class SeededTemplateVersionsTests
{
    /// <summary>Version id to canonical hash, as the seed stores them today (Standard version 1).</summary>
    private static readonly Dictionary<int, string> PinnedHashes = new()
    {
        [1] = "d0888ba3561f7977ff57391887defd8aa82880606a3362ae8bdc34c85e7b3f24"
    };

    [Fact]
    public void Every_seeded_template_version_reads_and_keeps_its_hash()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var rows = new List<(int Id, string Layout, string? Hash)>();
        using (var connection = new SqliteConnection(GlobalConfig.ConnectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT ID, Layout, ContentHash FROM ReportTemplateVersions ORDER BY ID";
            using var reader = command.ExecuteReader();
            while (reader.Read()) rows.Add((reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        Assert.NotEmpty(rows);
        var found = new Dictionary<int, string>();
        foreach (var (id, json, hash) in rows)
        {
            var read = LayoutJson.Read(json);
            Assert.True(read.Layout is not null, $"version {id}: " + string.Join("; ", read.Errors.Select(e => e.Path + " " + e.Message)));
            var computed = LayoutJson.ComputeHash(LayoutJson.Canonical(read.Layout!));
            Assert.Equal(hash, computed);
            found[id] = computed;

            var problems = TemplateValidator.Validate(read.Layout!, "Any", null)
                .Where(p => p.Code is "R604" or "R607").Select(p => p.Code + " " + p.Message).ToList();
            Assert.True(problems.Count == 0, $"version {id}: " + string.Join(" | ", problems));
        }

        Assert.Equal(PinnedHashes, found);
    }
}
