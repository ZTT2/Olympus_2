using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>
/// WP-07 step 0: how each reader of number text reads the same inputs on an English and a German computer. The rows
/// were pinned (green) on the code before WP-07; a row WP-07 changed says so in its comment, with the reason. The stored
/// dose input reads like the reference Number field (both use <see cref="NumberText.TryParseStored"/>).
/// "none" is no value; a list is [a|b]; "kept" means opening and saving leaves the stored text as it is.
/// </summary>
public class NumberTextCharacterisationTests
{
    // text | reference Number (en, de) | reference number list | stored reading | typed reading (en, de) | pasted page cell (en, de) | upgraded list | focal small/large
    private static readonly string[] Table =
    [
        "7.5        | 7.5    | 7.5    | [7.5]        | 7.5  | 7.5    | 7.5    | 7.5     | 7.5     | kept          | 7.5/7.5",
        "7,5        | 7.5    | 7.5    | [7|5]        | none | none   | 7.5    | 7.5     | 7.5     | kept          | -/-",     // WP-07: en Number reads the decimal comma; list and focal spots no longer rewritten
        "-0,5       | -0.5   | -0.5   | [-0|5]       | none | none   | -0.5   | -0.5    | -0.5    | kept          | -/-",     // WP-07: as "7,5"
        ",5         | none   | 0.5    | [5]          | none | none   | 0.5    | 0.5     | 0.5     | kept          | 5/5",
        "7,         | none   | 7      | [7]          | none | none   | 7      | none    | none    | kept          | 7/7",
        "1,5E-3     | none   | 0.0015 | [1|0.005]    | none | none   | 0.0015 | 0.0015  | 0.0015  | 1; 5E-3       | -/-",     // WP-07: focal spots with a decimal comma are not upgraded
        "0,125      | none   | 0.125  | [0|125]      | none | none   | 0.125  | 0.125   | 0.125   | kept          | -/-",     // WP-07: list and focal spots not rewritten; the Number stays no value in English (one digit, ",", three digits)
        "1,000      | none   | 1      | [1|0]        | none | none   | 1      | 1000?   | 1?      | kept          | -/-",     // WP-07: thousands form stays no value; list and focal spots not rewritten
        "12,500     | none   | 12.5   | [12|500]     | none | none   | 12.5   | 12500?  | 12.5?   | kept          | -/-",     // WP-07: as "1,000"
        "125,000    | none   | 125    | [125|0]      | none | none   | 125    | 125000? | 125?    | kept          | -/-",     // WP-07: as "1,000"
        "1,0000     | 1      | 1      | [1|0]        | none | none   | 1      | 1       | 1       | kept          | -/-",     // WP-07: as "7,5"
        "0,12       | 0.12   | 0.12   | [0|12]       | none | none   | 0.12   | 0.12    | 0.12    | kept          | -/-",     // WP-07: as "7,5"
        "1.000      | 1      | 1      | [1]          | 1    | 1      | 1      | 1?      | 1000?   | kept          | 1/1",
        "12.500     | 12.5   | 12.5   | [12.5]       | 12.5 | 12.5   | 12.5   | 12.5?   | 12500?  | kept          | 12.5/12.5",
        "70, 80, 100| none   | none   | [70|80|100]  | none | none   | none   | none    | none    | 70; 80; 100   | 70/100",
        "70,80,100  | none   | none   | [70|80|100]  | none | none   | none   | none    | none    | 70; 80; 100   | -/-",     // WP-07: "," between digits without "." is not read as focal spots
        "0.6,1.2    | none   | none   | [0.6|1.2]    | none | none   | none   | none    | none    | 0.6; 1.2      | 0.6/1.2",
        "7; 5       | none   | none   | [7|5]        | none | none   | none   | none    | none    | kept          | 5/7",
        "0,6 / 1,2  | none   | none   | [0|2]        | none | none   | none   | none    | none    | kept          | -/-",     // WP-07: the focal-spot rewriter (small 0, large 6) and the list split stop
    ];

    private sealed record Row(string Text, string RefEn, string RefDe, string List, string Reading, string TypedEn, string TypedDe,
        string PageEn, string PageDe, string Upgrade, string Focal);

    private static Row Parse(string line)
    {
        var c = line.Split('|', StringSplitOptions.TrimEntries);
        // The list cells hold "|" inside brackets: put them back together.
        var cells = new List<string>();
        for (var i = 0; i < c.Length; i++)
        {
            if (c[i].StartsWith('[') && !c[i].EndsWith(']'))
            {
                var parts = new List<string> { c[i] };
                while (!c[i].EndsWith(']')) parts.Add(c[++i]);
                cells.Add(string.Join("|", parts));
            }
            else cells.Add(c[i]);
        }
        return new Row(cells[0], cells[1], cells[2], cells[3], cells[4], cells[5], cells[6], cells[7], cells[8], cells[9], cells[10]);
    }

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var line in Table)
            foreach (var culture in new[] { "en-US", "de-DE" })
                data.Add(culture, Parse(line).Text);
        return data;
    }

    private static Row RowFor(string text) => Table.Select(Parse).Single(r => r.Text == text);

    private static string R(double? v) => v is { } d ? d.ToString("R", CultureInfo.InvariantCulture) : "none";

    private static string L(IEnumerable<double> v) => "[" + string.Join("|", v.Select(d => d.ToString("R", CultureInfo.InvariantCulture))) + "]";

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reference_Number_field(string culture, string text)
    {
        var row = RowFor(text);
        using var _ = TestCulture.Use(culture);
        var expected = culture == "en-US" ? row.RefEn : row.RefDe;
        Assert.Equal(expected, ReferenceModelSchema.TryParseNumber(text, out var v) ? R(v) : "none");
        var field = ReferenceModelSchema.FieldsFor(ModalityGroup.XRay, Modalities.XRayRoom).First(f => f.Key == "focalSpotSmall");
        // Validation keeps the reader before WP-07 (the typed-reading column), so a stored "7,5" is still refused in English.
        Assert.Equal((culture == "en-US" ? row.TypedEn : row.TypedDe) == "none", ReferenceModelSchema.Validate(field, text) is not null);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reference_number_list(string culture, string text)
    {
        using var _ = TestCulture.Use(culture);
        Assert.Equal(RowFor(text).List, L(ReferenceModelSchema.NumbersOf(text)));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Test_reading_stored_and_typed(string culture, string text)
    {
        var row = RowFor(text);
        using var _ = TestCulture.Use(culture);
        Assert.Equal(row.Reading, R(ReadingKeys.ParseNumber(text)));
        Assert.Equal(culture == "en-US" ? row.TypedEn : row.TypedDe, TestFormat.TryParse(text, out var v) ? R(v) : "none");
    }

    /// <summary>Dose inputs: the typed reader (QC values use it too) and the stored inputs a dose report re-reads.</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Dose_input_typed_and_stored(string culture, string text)
    {
        var row = RowFor(text);
        using var _ = TestCulture.Use(culture);
        Assert.Equal(culture == "en-US" ? row.TypedEn : row.TypedDe, DoseWorksheet.TryNumber(text, out var v) ? R(v) : "none");

        var stored = DoseWorksheet.Calculate(DoseReport.Fetal, DoseWorksheet.FetalEntered, new Dictionary<string, string?> { ["fetal"] = text });
        var expected = culture == "en-US" ? row.RefEn : row.RefDe;
        var read = stored.Results.TryGetValue(DoseWorksheet.FetalDose, out var dose) ? R(dose)
            : stored.Problem?.Contains("is not a number") == true ? "none" : "refused";
        Assert.Equal(expected.StartsWith('-') ? "refused" : expected, read);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Pasted_page_cell(string culture, string text)
    {
        var row = RowFor(text);
        using var _ = TestCulture.Use(culture);
        var page = PageClipboard.ParseNumber(text, CultureInfo.CurrentCulture);
        Assert.Equal(culture == "en-US" ? row.PageEn : row.PageDe, R(page.Value) + (page.Ambiguous ? "?" : ""));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Opening_an_older_model_list_and_focal_spots(string culture, string text)
    {
        var row = RowFor(text);
        using var _ = TestCulture.Use(culture);
        var ct = new ReferenceModel { Modality = ModalityGroup.CT, UnitType = Modalities.CT };
        ct.Values["kvSettings"] = text;
        Assert.Equal(row.Upgrade, ReferenceModelSchema.Upgrade(ct).Values.GetValueOrDefault("kvSettings") ?? "kept");

        var xray = new ReferenceModel { Modality = ModalityGroup.XRay, UnitType = Modalities.XRayRoom };
        xray.Values["focalSpots"] = text;
        var up = ReferenceModelSchema.Upgrade(xray);
        Assert.Equal(row.Focal, $"{up.Values.GetValueOrDefault("focalSpotSmall") ?? "-"}/{up.Values.GetValueOrDefault("focalSpotLarge") ?? "-"}");
        Assert.Equal(row.Focal != "-/-", up.Replaced.Contains("focalSpots"));
    }
}
