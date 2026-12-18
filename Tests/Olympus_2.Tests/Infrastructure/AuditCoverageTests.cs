using System.Text.RegularExpressions;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
/// WP-03d guard (A05-02 class): for each audited update, every column the UPDATE statement sets is either audited (its field name
/// appears in the same method's <c>RecordChanges</c> list) or listed here as not audited, with the reason. A column added to the
/// UPDATE and to neither list fails this test, so a saved-but-unaudited field can't come back unnoticed.
/// </summary>
public class AuditCoverageTests
{
    /// <summary>
    /// One audited update: the source file and method holding the UPDATE of <paramref name="Table"/>, the file and method holding
    /// its <c>RecordChanges</c> list (the same unless the audit lives in a partial), each audited column with its audit field name,
    /// and each column that is not audited with the reason.
    /// </summary>
    public sealed record AuditedUpdate(string Entity, string File, string Method, string Table,
        IReadOnlyDictionary<string, string> Audited, IReadOnlyDictionary<string, string> NotAudited,
        string? AuditFile = null, string? AuditMethod = null);

    private const string Bookkeeping = "set by the program on every save, not a user's edit";

    public static readonly AuditedUpdate[] Updates =
    [
        new("Unit", "Models/EquipmentManager.cs", "EditUnit", "Units",
            new Dictionary<string, string>
            {
                ["SiteID"] = "Site", ["Modality"] = "Modality", ["Make"] = "Make", ["Model"] = "Model", ["SerialNumber"] = "SerialNumber",
                ["ModelNumber"] = "ModelNumber", ["LocalID"] = "LocalID", ["Department"] = "Department", ["Photopath"] = "Photopath",
                ["Room"] = "Room", ["Notes"] = "Notes", ["Owner"] = "Owner", ["ReferenceModelID"] = "ReferenceModel",
                ["TestIntervalMonths"] = "TestIntervalMonths", ["ManufactureDate"] = "ManufactureDate",
                ["ServiceStatus"] = "ServiceStatus", ["InstallDate"] = "InstallDate", ["AcceptanceTestDate"] = "AcceptanceTestDate",
                ["SoftwareVersion"] = "SoftwareVersion", ["Location"] = "Location", ["ServiceContact"] = "ServiceContact",
                ["ServiceContract"] = "ServiceContract", ["WarrantyEndDate"] = "WarrantyEndDate", ["ServiceContractEndDate"] = "ServiceContractEndDate",
                ["Features"] = "Features", ["DetectorSerial"] = "DetectorSerial", ["TubeSerial"] = "TubeSerial", ["RegulatedIn"] = "RegulatedIn"
            },
            new Dictionary<string, string>()),
        new("Site", "Models/EquipmentManager.cs", "EditSite", "Sites",
            new Dictionary<string, string>
            {
                ["FacilityName"] = "FacilityName", ["SiteName"] = "SiteName", ["AddressLine1"] = "AddressLine1", ["AddressLine2"] = "AddressLine2",
                ["City"] = "City", ["State"] = "State", ["ZIP"] = "ZIP", ["Photopath"] = "Photopath", ["Shortcode"] = "Shortcode",
                ["CurrentTestStatus"] = "CurrentTestStatus", ["Owner"] = "Owner",
                ["Latitude"] = "Latitude", ["Longitude"] = "Longitude", ["Country"] = "Country"
            },
            new Dictionary<string, string>()),
        new("User", "Models/UserManager.cs", "UpdateProfile", "Users",
            new Dictionary<string, string>
            {
                ["Username"] = "Username", ["AccessLevel"] = "AccessLevel", ["FirstName"] = "FirstName", ["LastName"] = "LastName",
                ["Title"] = "Title", ["Role"] = "Role", ["OfficeNumber"] = "OfficeNumber", ["Email"] = "Email", ["Phone"] = "Phone",
                ["CanEnterDailyQc"] = "CanEnterDailyQc", ["SupervisorID"] = "SupervisorID", ["ActiveUntil"] = "ActiveUntil", ["SeniorReviewer"] = "SeniorReviewer", ["ClientModalities"] = "ClientModalities"
            },
            new Dictionary<string, string>()),
        new("QcCheck", "Models/Qc/QualityControl.cs", "UpdateCheck", "QcChecks",
            new Dictionary<string, string>
            {
                ["Frequency"] = "Frequency", ["Name"] = "Name", ["LowLimit"] = "LowLimit", ["HighLimit"] = "HighLimit", ["Units"] = "Units",
                ["WorkingDays"] = "WorkingDays", ["Procedure"] = "Procedure", ["ChecklistVersionID"] = "ChecklistVersionID"
            },
            new Dictionary<string, string>()),
        new("ServiceCall", "Models/ServiceCalls.cs", "Update", "ServiceCalls",
            new Dictionary<string, string>
            {
                ["OpenedDate"] = "OpenedDate", ["ClosedDate"] = "ClosedDate", ["Vendor"] = "Vendor", ["Description"] = "Description"
            },
            new Dictionary<string, string>()),
        new("TestIssue", "Models/Testing/TestIssues.cs", "Update", "TestIssues",
            new Dictionary<string, string> { ["Severity"] = "Severity", ["Responsible"] = "Responsible", ["NotifiedDate"] = "NotifiedDate" },
            new Dictionary<string, string>()),
        new("Regulation", "Models/Compliance/Regulations.cs", "Save", "Regulations",
            new Dictionary<string, string>
            {
                ["Jurisdiction"] = "Jurisdiction", ["Modality"] = "Modality", ["Citation"] = "Citation", ["Title"] = "Title", ["Requirement"] = "Requirement", ["Url"] = "Url",
                ["EffectiveDate"] = "EffectiveDate", ["ReviewDate"] = "ReviewDate", ["ReviewedDate"] = "ReviewedDate", ["ReviewedBy"] = "ReviewedBy", ["Notes"] = "Notes"
            },
            new Dictionary<string, string> { ["ModifiedDate"] = Bookkeeping }),
        new("RegulatoryRequirement", "Models/Compliance/RegulatoryRequirements.cs", "Write", "RegulatoryRequirements",
            new Dictionary<string, string>
            {
                ["Jurisdiction"] = "Jurisdiction", ["Modality"] = "Modality", ["Topic"] = "Topic", ["Requirement"] = "Requirement", ["LimitText"] = "LimitText",
                ["Frequency"] = "Frequency", ["Citation"] = "Citation", ["Url"] = "Url", ["Status"] = "Status"
            },
            new Dictionary<string, string> { ["ModifiedDate"] = Bookkeeping }, "Models/Compliance/RegulatoryRequirements.cs", "AuditChanges"),
        new("StandardFinding", "Models/Testing/StandardFindings.cs", "Save", "StandardFindings",
            new Dictionary<string, string>
            {
                ["Title"] = "Title", ["Finding"] = "Finding", ["Recommendation"] = "Recommendation", ["Modality"] = "Modality",
                ["TestPattern"] = "TestPattern", ["Active"] = "Active"
            },
            new Dictionary<string, string> { ["ModifiedDate"] = Bookkeeping }),
        new("ImageSeries", "Models/Imaging/ImageSeriesManager.cs", "UpdateDetails", "ImageSeries",
            new Dictionary<string, string> { ["ScanSetting"] = "ScanSetting", ["Description"] = "Description", ["Notes"] = "Notes" },
            new Dictionary<string, string> { ["ModifiedAt"] = Bookkeeping }),
        new("DoseReport", "Models/Dosimetry/DoseReports.cs", "Save", "DoseReports",
            new Dictionary<string, string>
            {
                ["SiteID"] = "Site", ["ExamType"] = "ExamType", ["ExamDate"] = "ExamDate", ["Physicist"] = "Physicist",
                ["InputsJson"] = "Input ", ["ResultsJson"] = "Results", ["Method"] = "Method"
            },
            new Dictionary<string, string>
            {
                ["Notes"] = "not audited verbatim, because free text may hold patient details: a change is recorded as \"changed\" only",
                ["FollowUpPlan"] = "not audited verbatim, because free text may hold patient details: a change is recorded as \"changed\" only",
                ["PatientMRN"] = "patient identifier: never written to the audit trail",
                ["PatientName"] = "patient identifier: never written to the audit trail",
                ["PatientDOB"] = "patient identifier: never written to the audit trail",
                ["ModifiedDate"] = Bookkeeping
            },
            "Models/Dosimetry/DoseReports.Audit.cs", "Changes"),
    ];

    public static TheoryData<string> Entities()
    {
        var data = new TheoryData<string>();
        foreach (var u in Updates) data.Add(u.Entity);
        return data;
    }

    private static readonly Lazy<string> Root = new(RepoRoot.Find);

    /// <summary>The text of the method from its declaration to its closing brace at class-member indentation.</summary>
    internal static string MethodText(string file, string method)
    {
        var text = File.ReadAllText(Path.Combine(Root.Value, file)).Replace("\r\n", "\n");
        var start = Regex.Match(text, $@"\n    [a-z ]*static [^\n=]*?\b{Regex.Escape(method)}\(");
        Assert.True(start.Success, $"{file}: no method {method}");
        var end = text.IndexOf("\n    }\n", start.Index, StringComparison.Ordinal);
        Assert.True(end > start.Index, $"{file}: {method} has no closing brace");
        return text[start.Index..end];
    }

    /// <summary>
    /// The text of the one overload of the method that holds the UPDATE of the table: a method may open the connection and leave the work to
    /// an overload inside the caller's transaction. Two overloads that each update the table fail here, so none goes unread.
    /// </summary>
    internal static string UpdatingMethodText(string file, string method, string table)
    {
        var text = File.ReadAllText(Path.Combine(Root.Value, file)).Replace("\r\n", "\n");
        var starts = Regex.Matches(text, $@"\n    [a-z ]*static [^\n=]*?\b{Regex.Escape(method)}\(").Select(m => m.Index).ToList();
        Assert.True(starts.Count > 0, $"{file}: no method {method}");
        // An expression body has no closing brace of its own, so its text runs into the next method: each UPDATE counts for the last start before it.
        var holding = new Dictionary<int, string>();
        foreach (var start in starts)
        {
            var end = text.IndexOf("\n    }\n", start, StringComparison.Ordinal);
            Assert.True(end > start, $"{file}: {method} has no closing brace");
            if (Regex.Match(text[start..end], $@"UPDATE\s+{table}\s+SET\s") is { Success: true } update) holding[start + update.Index] = text[start..end];
        }

        Assert.True(holding.Count == 1, $"{file}: {holding.Count} overloads of {method} update {table}; the guard reads exactly one");
        return holding.Values.Single();
    }

    /// <summary>The columns the method's UPDATE of the table sets.</summary>
    internal static List<string> SetColumns(string methodText, string table)
    {
        var update = Regex.Match(methodText, $@"UPDATE\s+{table}\s+SET\s+(.+?)\s+WHERE\s", RegexOptions.Singleline);
        Assert.True(update.Success, $"no UPDATE {table} … SET … WHERE found");
        return update.Groups[1].Value.Split(',').Select(part => Regex.Match(part.Trim(), @"^(\w+)\s*=").Groups[1].Value)
            .Where(c => c.Length > 0).ToList();
    }

    [Theory]
    [MemberData(nameof(Entities))]
    public void Every_updated_column_is_audited_or_listed_as_not_audited_with_a_reason(string entity)
    {
        var u = Updates.Single(x => x.Entity == entity);
        var sql = UpdatingMethodText(u.File, u.Method, u.Table);
        var audit = u.AuditFile is null ? sql : MethodText(u.AuditFile, u.AuditMethod!);
        Assert.Contains("RecordChanges", u.AuditFile is null ? sql : sql + audit, StringComparison.Ordinal);
        var columns = SetColumns(sql, u.Table);
        Assert.NotEmpty(columns);

        foreach (var column in columns)
        {
            var audited = u.Audited.ContainsKey(column);
            var excused = u.NotAudited.TryGetValue(column, out var reason) && !string.IsNullOrWhiteSpace(reason);
            Assert.True(audited || excused,
                $"{entity}: {u.Method} updates {column}, which is neither audited nor listed as not audited (with the reason) in {nameof(AuditCoverageTests)}");
            Assert.False(audited && excused, $"{entity}: {column} is in both lists");
            if (audited)
            {
                var field = u.Audited[column];
                Assert.True(audit.Contains($"(\"{field}\"", StringComparison.Ordinal) || audit.Contains($"$\"{field}", StringComparison.Ordinal),
                    $"{entity}: {column} is listed as audited as \"{field}\", but {u.AuditMethod ?? u.Method}'s audit list has no such field");
            }
        }

        foreach (var listed in u.Audited.Keys.Concat(u.NotAudited.Keys))
            Assert.True(columns.Contains(listed), $"{entity}: {listed} is listed but {u.Method} no longer updates it; remove it from the list");
    }

    [Fact]
    public void The_guard_reads_a_known_update()
    {
        var columns = SetColumns(UpdatingMethodText("Models/ServiceCalls.cs", "Update", "ServiceCalls"), "ServiceCalls");
        Assert.Equal(["OpenedDate", "ClosedDate", "Vendor", "Description"], columns);
    }
}
