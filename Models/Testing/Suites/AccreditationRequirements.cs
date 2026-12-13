using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>A published document the requirement dataset cites: title, edition, publisher, where to read it, and a short name for citations.</summary>
public sealed record RequirementSource(string Id, string Title, string Edition, string Publisher, string Url, string Short);

/// <summary>
/// A requirement set (SUI.04): the requirements of one source for one kind of check, such as "ACR CT annual physicist survey". The
/// modality is a canonical <see cref="Modalities"/> name, or null when Olympus has no modality for it (a linac, TG-142).
/// </summary>
public sealed record RequirementSet(string Id, string SourceId, string Name, string? Modality, string Frequency, string? Note);

/// <summary>
/// One accreditation requirement: a short paraphrased name (never the source's text), its frequency, the tolerance as a short text,
/// the kind of limit with its numbers and unit, and where in the source it is (section, table, page). <see cref="Kind"/> is one of
/// <see cref="RequirementKinds"/>.
/// </summary>
public sealed record AccreditationRequirement(string Id, string SetId, string Group, string Name, string Frequency, string Tolerance,
    string Kind, double? Min, double? Max, string? Unit, string Reference, IReadOnlyList<string> Keywords);

/// <summary>The kinds of limit a requirement has; a starter pack writes a test of the matching shape.</summary>
public static class RequirementKinds
{
    /// <summary>The result must be at most <see cref="AccreditationRequirement.Max"/>.</summary>
    public const string Max = "max";

    /// <summary>The result must be at least <see cref="AccreditationRequirement.Min"/>.</summary>
    public const string Min = "min";

    /// <summary>The result must be between the two limits.</summary>
    public const string Range = "range";

    /// <summary>The deviation from a target must be within ± <see cref="AccreditationRequirement.Max"/>.</summary>
    public const string Absolute = "abs";

    /// <summary>The percent difference from a reference must be within ± <see cref="AccreditationRequirement.Max"/> %.</summary>
    public const string Percent = "pct";

    /// <summary>A pass or fail check.</summary>
    public const string Check = "check";

    /// <summary>Recorded, with no limit.</summary>
    public const string Info = "info";

    public static readonly IReadOnlyList<string> All = [Max, Min, Range, Absolute, Percent, Check, Info];
}

/// <summary>
/// The built-in accreditation requirement dataset (SUI.04, SUI.19): <c>Accreditation/requirement-sets.json</c>, an embedded resource
/// with its own <see cref="DatasetVersion"/>. Facts only: names are paraphrased, numbers carry their citation. The whole dataset is
/// a draft until an administrator records that a physicist verified this version (<see cref="RequirementVerification"/>).
/// </summary>
public sealed class RequirementDataset
{
    /// <summary>The embedded resource name.</summary>
    public const string ResourceName = "Accreditation.requirement-sets.json";

    /// <summary>The file format this build reads.</summary>
    public const int FormatVersion = 1;

    private RequirementDataset(string version, string status, IReadOnlyList<RequirementSource> sources, IReadOnlyList<RequirementSet> sets,
        IReadOnlyList<AccreditationRequirement> requirements)
    {
        DatasetVersion = version;
        Status = status;
        Sources = sources;
        Sets = sets;
        Requirements = requirements;
    }

    /// <summary>The dataset's own version, such as "2026.12-1"; a verification holds for this version only.</summary>
    public string DatasetVersion { get; }

    /// <summary>What the file says about its state.</summary>
    public string Status { get; }

    public IReadOnlyList<RequirementSource> Sources { get; }
    public IReadOnlyList<RequirementSet> Sets { get; }
    public IReadOnlyList<AccreditationRequirement> Requirements { get; }

    private static readonly Lazy<RequirementDataset> BuiltIn = new(() =>
    {
        using var stream = typeof(RequirementDataset).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        using var reader = new System.IO.StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    /// <summary>The dataset built into this version of Olympus.</summary>
    public static RequirementDataset Current => BuiltIn.Value;

    public RequirementSource? Source(string? id) => Sources.FirstOrDefault(s => s.Id == id);
    public RequirementSet? Set(string? id) => Sets.FirstOrDefault(s => s.Id == id);
    public AccreditationRequirement? Requirement(string? id) => Requirements.FirstOrDefault(r => r.Id == id);

    /// <summary>The requirements of a set, in file order.</summary>
    public IReadOnlyList<AccreditationRequirement> In(string setId) => Requirements.Where(r => r.SetId == setId).ToList();

    /// <summary>The sets for a modality (any spelling), then the sets with no modality.</summary>
    public IReadOnlyList<RequirementSet> SetsFor(string? modality)
    {
        var canonical = Modalities.Normalize(modality);
        return Sets.Where(s => s.Modality == canonical).ToList();
    }

    /// <summary>"ACR CT QC Manual 2017, QMP Annual QC G, p.74": the citation a starter pack writes in a test's source.</summary>
    public string Citation(AccreditationRequirement r)
    {
        var source = Set(r.SetId) is { } set ? Source(set.SourceId) : null;
        return source is null ? r.Reference : $"{source.Short}, {r.Reference}";
    }

    private sealed class FileShape
    {
        public string? Format { get; set; }
        public int FormatVersion { get; set; }
        public string? DatasetVersion { get; set; }
        public string? Status { get; set; }
        public List<SourceShape>? Sources { get; set; }
        public List<SetShape>? Sets { get; set; }
        public List<RequirementShape>? Requirements { get; set; }
    }

    private sealed class SourceShape
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public string? Edition { get; set; }
        public string? Publisher { get; set; }
        public string? Url { get; set; }
        public string? Short { get; set; }
    }

    private sealed class SetShape
    {
        public string? Id { get; set; }
        public string? Source { get; set; }
        public string? Name { get; set; }
        public string? Modality { get; set; }
        public string? Frequency { get; set; }
        public string? Note { get; set; }
    }

    private sealed class RequirementShape
    {
        public string? Id { get; set; }
        public string? Set { get; set; }
        public string? Group { get; set; }
        public string? Name { get; set; }
        public string? Frequency { get; set; }
        public string? Tolerance { get; set; }
        public string? Kind { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public string? Unit { get; set; }
        public string? Reference { get; set; }
        public List<string>? Keywords { get; set; }
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>
    /// Reads and checks a dataset file: unique ids, every set naming a source and every requirement a set, a known modality, a known kind
    /// with the numbers it needs. Throws <see cref="FormatException"/> naming the first problem.
    /// </summary>
    public static RequirementDataset Parse(string json)
    {
        FileShape file;
        try
        {
            file = JsonSerializer.Deserialize<FileShape>(json, Json) ?? throw new FormatException("The requirement dataset is empty.");
        }
        catch (JsonException e)
        {
            throw new FormatException("The requirement dataset can't be read: " + e.Message, e);
        }
        if (file.Format != "olympus-requirements") throw new FormatException("This is not an Olympus requirement dataset.");
        if (file.FormatVersion != FormatVersion) throw new FormatException($"Requirement dataset format {file.FormatVersion} is not supported.");
        var sources = (file.Sources ?? []).Select(s => new RequirementSource(Need(s.Id, "source id"), Need(s.Title, "source title"),
            Need(s.Edition, "source edition"), Need(s.Publisher, "source publisher"), Need(s.Url, "source url"), Need(s.Short, "source short name"))).ToList();
        Unique(sources.Select(s => s.Id), "source");
        var sets = new List<RequirementSet>();
        foreach (var s in file.Sets ?? [])
        {
            var id = Need(s.Id, "set id");
            if (sources.All(x => x.Id != s.Source)) throw new FormatException($"Set {id} names an unknown source.");
            if (s.Modality is not null && Array.IndexOf(Modalities.All, s.Modality) < 0) throw new FormatException($"Set {id} names an unknown modality.");
            sets.Add(new RequirementSet(id, s.Source!, Need(s.Name, "set name"), s.Modality, Need(s.Frequency, "set frequency"), s.Note));
        }
        Unique(sets.Select(s => s.Id), "set");
        var requirements = new List<AccreditationRequirement>();
        foreach (var r in file.Requirements ?? [])
        {
            var id = Need(r.Id, "requirement id");
            if (!SuiteJson.IsRequirementId(id)) throw new FormatException($"Requirement id {id} is not valid.");
            if (sets.All(x => x.Id != r.Set)) throw new FormatException($"Requirement {id} names an unknown set.");
            var kind = Need(r.Kind, "requirement kind");
            if (!RequirementKinds.All.Contains(kind)) throw new FormatException($"Requirement {id} has an unknown kind.");
            var needsMin = kind is RequirementKinds.Min or RequirementKinds.Range;
            var needsMax = kind is RequirementKinds.Max or RequirementKinds.Range or RequirementKinds.Absolute or RequirementKinds.Percent;
            if (needsMin && r.Min is null || needsMax && r.Max is null) throw new FormatException($"Requirement {id} lacks the limit its kind needs.");
            if (kind == RequirementKinds.Range && r.Min > r.Max) throw new FormatException($"Requirement {id} has a minimum above its maximum.");
            requirements.Add(new AccreditationRequirement(id, r.Set!, Need(r.Group, "requirement group"), Need(r.Name, "requirement name"),
                Need(r.Frequency, "requirement frequency"), Need(r.Tolerance, "requirement tolerance"), kind, r.Min, r.Max, r.Unit,
                Need(r.Reference, "requirement reference"), r.Keywords ?? []));
        }
        Unique(requirements.Select(r => r.Id), "requirement");
        return new RequirementDataset(Need(file.DatasetVersion, "dataset version"), file.Status ?? string.Empty, sources, sets, requirements);
    }

    private static string Need(string? value, string what) =>
        string.IsNullOrWhiteSpace(value) ? throw new FormatException($"A {what} is missing.") : value.Trim();

    private static void Unique(IEnumerable<string> ids, string what)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
            if (!seen.Add(id)) throw new FormatException($"The {what} id {id} is used twice.");
    }
}

/// <summary>Who recorded that a physicist verified a version of the requirement dataset, and when.</summary>
public sealed record RequirementVerificationState(string DatasetVersion, int? UserId, string By, DateTime Date);

/// <summary>
/// The dataset verification (SUI.04): until an administrator records that a physicist checked this version of the requirement dataset
/// against the sources, every screen and export marks it "Draft — to be verified by a physicist". Kept in the synced, administrator-only
/// <c>AppSettings</c> key <see cref="SettingKey"/> as "version|userId|name|date"; a newer built-in version is a draft again. Audited.
/// </summary>
public static class RequirementVerification
{
    /// <summary>The synced administrator-only setting key (SyncSchema 63).</summary>
    public const string SettingKey = "RequirementDatasetVerified";

    /// <summary>The label every screen and export shows while the dataset is not verified.</summary>
    public const string DraftLabel = "Draft — to be verified by a physicist";

    /// <summary>The stored verification, or null (none, unreadable, or the setting table does not exist yet).</summary>
    public static RequirementVerificationState? Read()
    {
        string? value;
        try
        {
            value = AppSettings.Get(SettingKey);
        }
        catch (SqliteException)   // missing table, busy or locked: show the dataset as a draft rather than fail the page
        {
            return null;
        }
        return ParseValue(value);
    }

    /// <summary>Reads the stored text; null when it is blank or malformed.</summary>
    public static RequirementVerificationState? ParseValue(string? value)
    {
        var parts = value?.Split('|');
        if (parts is not { Length: 4 } || string.IsNullOrWhiteSpace(parts[0])) return null;
        if (!DateTime.TryParse(parts[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)) return null;
        int? user = int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;
        return new RequirementVerificationState(parts[0], user, parts[2], date);
    }

    /// <summary>True when the stored verification is for <paramref name="dataset"/>'s version.</summary>
    public static bool IsVerified(RequirementDataset dataset, RequirementVerificationState? state) =>
        state is not null && state.DatasetVersion == dataset.DatasetVersion;

    /// <summary>"Verified by jlee on 2026-12-13 (dataset 2026.12-1)" or the draft label.</summary>
    public static string Text(RequirementDataset dataset, RequirementVerificationState? state) =>
        IsVerified(dataset, state)
            ? $"Verified by {state!.By} on {state.Date.ToLocalTime().ToIsoDay()} (dataset {dataset.DatasetVersion})"
            : $"{DraftLabel} (dataset {dataset.DatasetVersion})";

    /// <summary>Records that a physicist verified the current dataset version (administrators only, audited).</summary>
    public static void MarkVerified(RequirementDataset dataset)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can mark the requirement dataset verified.");
        var by = AuditTrail.CurrentUserName.Replace('|', '/');
        var value = string.Join('|', dataset.DatasetVersion.Replace('|', '/'),
            GlobalConfig.currentUser?.UserId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, by,
            DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        Write(value, $"Verified dataset {dataset.DatasetVersion}");
    }

    /// <summary>Takes the verification back: the dataset is a draft again (administrators only, audited).</summary>
    public static void MarkDraft()
    {
        ClientAccess.EnsureAdministrator("Only an administrator can mark the requirement dataset as a draft.");
        Write(null, "Draft");
    }

    private static void Write(string? value, string audit)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AppSettings.Set(transaction, SettingKey, value);
        AuditTrail.Record(transaction, "AppSetting", SettingKey, "Changed", newValue: audit);
        transaction.Commit();
    }
}
