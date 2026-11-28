using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Suite export and import with step images (Stage C spec §6): the JSON-or-ZIP envelope, ImagesOf, PrepareImages and the content hash.</summary>
public class SuiteExportImagesTests
{
    private const string Folder = "TestSuites/images/";

    private static string PathFor(byte[] bytes) =>
        Folder + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()[..32] + ".png";

    private static byte[] Fake(byte seed) => new byte[] { 137, 80, 78, 71, seed, 1, 2, 3 };

    private static WalkthroughStep Step(string text, string? image = null) => new() { Text = text, Image = image };

    private static SuiteTest TestWith(string id, params WalkthroughStep[] steps)
    {
        var test = new SuiteTest { Id = id, Name = id.ToUpperInvariant(), Formula = "{x}", Inputs = { new SuiteInput { Id = "x", Label = "X" } } };
        test.Walkthrough.Steps = steps.ToList();
        return test;
    }

    private static SuiteDefinition Definition(params SuiteTest[] tests) => new() { Tests = tests.ToList() };

    private static SuiteVersion VersionOf(SuiteDefinition definition, bool withHash = false) => new()
    {
        VersionNumber = 1, State = SuiteStates.Published, SchemaVersion = SuiteDefinition.CurrentSchemaVersion,
        Definition = definition.ToJson(),
        ContentHash = withHash ? SuiteJson.ComputeHash(SuiteJson.Canonical(definition)) : null
    };

    private static readonly TestSuite Suite = new() { Modality = Modalities.CT, Name = "Suite" };

    private static byte[] Export(SuiteDefinition definition, Dictionary<string, byte[]> available, out bool isZip,
        out IReadOnlyList<string> missing, bool withHash = false) =>
        SuiteJson.ExportFile(Suite, VersionOf(definition, withHash), "Admin", p => available.GetValueOrDefault(p), out isZip, out missing);

    private static string Describe(SuiteJsonReadResult r) => string.Join("; ", r.Errors.Select(e => e.Path + " " + e.Message));

    // ---------------------------------------------------------------- export

    [Fact]
    public void ExportFile_embeds_exactly_the_images_the_definition_names_and_ReadFile_round_trips_them()
    {
        var a = Fake(1);
        var b = Fake(2);
        var unused = Fake(3);
        var definition = Definition(
            TestWith("one", Step("s1", Folder + "a.png"), Step("s2")),
            TestWith("two", Step("s1", Folder + "b.png"), Step("s2", Folder + "a.png")));
        var available = new Dictionary<string, byte[]> { [Folder + "a.png"] = a, [Folder + "b.png"] = b, [Folder + "c.png"] = unused };

        var file = Export(definition, available, out var isZip, out var missing);

        Assert.False(isZip);
        Assert.Empty(missing);
        var images = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(file))!["images"]!;
        Assert.Equal(new[] { Folder + "a.png", Folder + "b.png" }, images.Select(p => p.Key).OrderBy(k => k).ToArray());
        Assert.Equal(Convert.ToBase64String(a), (string)images[Folder + "a.png"]!);

        var read = SuiteJson.ReadFile(file);
        Assert.True(read.Result.Ok, Describe(read.Result));
        Assert.Equal(2, read.Images.Count);
        Assert.Equal(a, read.Images[Folder + "a.png"]);
        Assert.Equal(b, read.Images[Folder + "b.png"]);
        Assert.Equal(Folder + "b.png", read.Result.Definition!.Tests[1].Walkthrough.Steps[0].Image);
    }

    [Fact]
    public void A_suite_without_pictures_exports_with_no_images_property()
    {
        var definition = Definition(TestWith("one", Step("s1"), Step("s2")));

        var file = Export(definition, new Dictionary<string, byte[]> { [Folder + "a.png"] = Fake(1) }, out var isZip, out var missing);

        Assert.False(isZip);
        Assert.Empty(missing);
        Assert.False(((JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(file))!).ContainsKey("images"));
        var read = SuiteJson.ReadFile(file);
        Assert.True(read.Result.Ok, Describe(read.Result));
        Assert.Empty(read.Images);
    }

    [Fact]
    public void A_picture_the_reader_cannot_supply_is_left_out_and_listed_and_the_step_keeps_naming_it()
    {
        var definition = Definition(TestWith("one", Step("s1", Folder + "a.png"), Step("s2", Folder + "gone.png")));
        var available = new Dictionary<string, byte[]> { [Folder + "a.png"] = Fake(1) };

        var file = Export(definition, available, out _, out var missing);

        Assert.Equal(new[] { Folder + "gone.png" }, missing);
        var read = SuiteJson.ReadFile(file);
        Assert.True(read.Result.Ok, Describe(read.Result));
        Assert.Equal(new[] { Folder + "a.png" }, read.Images.Keys);
        Assert.Equal(Folder + "gone.png", read.Result.Definition!.Tests[0].Walkthrough.Steps[1].Image);
    }

    [Fact]
    public void A_file_over_20_MB_becomes_a_ZIP_that_round_trips()
    {
        var big = new byte[16 * 1024 * 1024];
        big[0] = 7;
        var small = Fake(9);
        var definition = Definition(TestWith("one", Step("s1", Folder + "big.png"), Step("s2", Folder + "small.png")));
        var available = new Dictionary<string, byte[]> { [Folder + "big.png"] = big, [Folder + "small.png"] = small };

        var file = Export(definition, available, out var isZip, out var missing);

        Assert.True(isZip);
        Assert.Empty(missing);
        Assert.Equal((byte)'P', file[0]);
        using (var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read))
        {
            var names = zip.Entries.Select(e => e.FullName).OrderBy(n => n).ToArray();
            Assert.Equal(new[] { "images/big.png", "images/small.png", "suite.json" }, names);
            using var reader = new StreamReader(zip.GetEntry("suite.json")!.Open());
            Assert.False(((JsonObject)JsonNode.Parse(reader.ReadToEnd())!).ContainsKey("images"));
        }

        var read = SuiteJson.ReadFile(file);
        Assert.True(read.Result.Ok, Describe(read.Result));
        Assert.Equal(2, read.Images.Count);
        Assert.Equal(big, read.Images[Folder + "big.png"]);
        Assert.Equal(small, read.Images[Folder + "small.png"]);
    }

    [Fact]
    public void ExportEnvelope_names_the_file_by_kind_and_form()
    {
        Assert.Equal("CT.olympus-suite.json", ExportEnvelope.SuggestedFileName("CT", "olympus-suite", false));
        Assert.Equal("CT.olympus-suite.zip", ExportEnvelope.SuggestedFileName("CT", "olympus-suite", true));
    }

    // ---------------------------------------------------------------- reading problems

    [Fact]
    public void ReadFile_of_a_corrupt_ZIP_gives_a_readable_error_and_does_not_throw()
    {
        var corrupt = new byte[] { (byte)'P', (byte)'K', 3, 4, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

        var read = SuiteJson.ReadFile(corrupt);

        Assert.False(read.Result.Ok);
        var error = Assert.Single(read.Result.Errors);
        Assert.Equal("file", error.Path);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        Assert.Empty(read.Images);
    }

    [Fact]
    public void ReadFile_of_a_ZIP_without_suite_json_gives_a_readable_error()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var w = new StreamWriter(zip.CreateEntry("images/a.png").Open());
            w.Write("x");
        }

        var read = SuiteJson.ReadFile(stream.ToArray());

        Assert.False(read.Result.Ok);
        var error = Assert.Single(read.Result.Errors);
        Assert.Equal("file", error.Path);
        Assert.Contains("suite.json", error.Message);
    }

    [Fact]
    public void ReadFile_with_a_picture_that_is_not_base64_names_its_path()
    {
        var definition = Definition(TestWith("one", Step("s1", Folder + "a.png")));
        var file = Export(definition, new Dictionary<string, byte[]> { [Folder + "a.png"] = Fake(1) }, out _, out _);
        var root = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(file))!;
        root["images"]![Folder + "a.png"] = "!!! not base64 !!!";

        var read = SuiteJson.ReadFile(Encoding.UTF8.GetBytes(root.ToJsonString()));

        Assert.False(read.Result.Ok);
        var error = Assert.Single(read.Result.Errors);
        Assert.Equal("file", error.Path);
        Assert.Contains(Folder + "a.png", error.Message);
    }

    [Fact]
    public void The_content_hash_of_a_file_exported_with_pictures_still_verifies()
    {
        var definition = Definition(TestWith("one", Step("plain"), Step("with picture", Folder + "a.png")));
        var file = Export(definition, new Dictionary<string, byte[]> { [Folder + "a.png"] = Fake(1) }, out var isZip, out _, withHash: true);

        var read = SuiteJson.ReadFile(file);

        Assert.False(isZip);
        Assert.True(read.Result.Ok, Describe(read.Result));
        Assert.True(read.Result.HashMatches);
        Assert.Empty(read.Result.Warnings);
    }

    // ---------------------------------------------------------------- ImagesOf

    private static SuiteDefinition DefinitionWithOverrides()
    {
        var patch = (JsonObject)JsonNode.Parse(
            "{\"walkthrough\":{\"steps\":[{\"text\":\"t\",\"image\":\"TestSuites/images/patch.png\"},\"plain\"]}}")!;
        return new SuiteDefinition
        {
            Tests = { TestWith("base", Step("s1", Folder + "base.png")) },
            Overrides =
            {
                new OverrideLayer
                {
                    Make = "Acme",
                    Ops =
                    {
                        new OverrideOp { Op = OverrideOp.Add, Test = TestWith("extra", Step("s1"), Step("s2", Folder + "added.png")) },
                        new OverrideOp { Op = OverrideOp.Replace, Id = "base", Test = TestWith("base", Step("s1", Folder + "replaced.png")) },
                        new OverrideOp { Op = OverrideOp.Patch, Id = "base", Set = patch },
                        new OverrideOp { Op = OverrideOp.Remove, Id = "gone" }
                    }
                }
            }
        };
    }

    [Fact]
    public void ImagesOf_reads_patch_keys_without_regard_to_case_like_the_resolver_merge()
    {
        var patch = (JsonObject)JsonNode.Parse("{\"Walkthrough\":{\"Steps\":[{\"text\":\"t\",\"Image\":\"TestSuites/images/cased.png\"}]}}")!;
        var definition = new SuiteDefinition
        {
            Overrides = { new OverrideLayer { Make = "Acme", Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = "base", Set = patch } } } }
        };

        Assert.Contains("TestSuites/images/cased.png", SuiteJson.ImagesOf(definition));
    }

    [Fact]
    public void ImagesOf_a_definition_with_no_pictures_is_empty()
    {
        var definition = Definition(TestWith("one", Step("s1")), TestWith("two"));

        Assert.Empty(SuiteJson.ImagesOf(definition));
        Assert.Empty(SuiteJson.ImagesOf(definition.ToJson()));
        Assert.Empty(SuiteJson.ImagesOf(new SuiteDefinition()));
    }

    [Fact]
    public void ImagesOf_includes_tests_added_by_override_ops_and_patch_steps()
    {
        var definition = DefinitionWithOverrides();
        var expected = new[] { Folder + "added.png", Folder + "base.png", Folder + "patch.png", Folder + "replaced.png" };

        Assert.Equal(expected, SuiteJson.ImagesOf(definition).OrderBy(p => p, StringComparer.Ordinal).ToArray());
        Assert.Equal(expected, SuiteJson.ImagesOf(definition.ToJson()).OrderBy(p => p, StringComparer.Ordinal).ToArray());
    }

    // ---------------------------------------------------------------- PrepareImages

    [Fact]
    public void PrepareImages_stores_each_distinct_picture_once_and_points_steps_at_the_computed_path()
    {
        var a = Fake(1);
        var b = Fake(2);
        var definition = Definition(
            TestWith("one", Step("s1", Folder + "a.png"), Step("s2", Folder + "b.png")),
            TestWith("two", Step("s1", Folder + "a.png")));
        var inFile = new Dictionary<string, byte[]> { [Folder + "a.png"] = a, [Folder + "b.png"] = b };
        var stored = new List<byte[]>();

        var result = SuiteJson.PrepareImages(definition, inFile, bytes => { stored.Add(bytes); return PathFor(bytes); });

        Assert.True(result.Ok);
        Assert.Empty(result.Warnings);
        Assert.Empty(result.Errors);
        Assert.Equal(2, stored.Count);
        Assert.Equal(PathFor(a), definition.Tests[0].Walkthrough.Steps[0].Image);
        Assert.Equal(PathFor(b), definition.Tests[0].Walkthrough.Steps[1].Image);
        Assert.Equal(PathFor(a), definition.Tests[1].Walkthrough.Steps[0].Image);
    }

    [Fact]
    public void PrepareImages_points_a_hand_edited_name_at_the_computed_name()
    {
        var bytes = Fake(5);
        var definition = Definition(TestWith("one", Step("s1", Folder + "my-hand-edit.png")));

        var result = SuiteJson.PrepareImages(definition, new Dictionary<string, byte[]> { [Folder + "my-hand-edit.png"] = bytes }, PathFor);

        Assert.True(result.Ok);
        Assert.Equal(PathFor(bytes), definition.Tests[0].Walkthrough.Steps[0].Image);
        Assert.NotEqual(Folder + "my-hand-edit.png", definition.Tests[0].Walkthrough.Steps[0].Image);
    }

    [Fact]
    public void PrepareImages_clears_an_absent_picture_and_warns_with_the_test_and_step()
    {
        var definition = Definition(TestWith("one", Step("s1"), Step("s2", Folder + "missing.png")));

        var result = SuiteJson.PrepareImages(definition, new Dictionary<string, byte[]>(), _ => throw new InvalidOperationException("nothing to store"));

        Assert.True(result.Ok);
        Assert.Null(definition.Tests[0].Walkthrough.Steps[1].Image);
        Assert.Equal("s2", definition.Tests[0].Walkthrough.Steps[1].Text);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("one", warning);
        Assert.Contains("step 2", warning);
        Assert.Contains(Folder + "missing.png", warning);
    }

    [Fact]
    public void PrepareImages_refuses_a_picture_the_store_cannot_decode_and_names_its_path()
    {
        var definition = Definition(TestWith("one", Step("s1", Folder + "bad.png")));

        var result = SuiteJson.PrepareImages(definition, new Dictionary<string, byte[]> { [Folder + "bad.png"] = Fake(1) }, _ => null);

        Assert.False(result.Ok);
        var error = Assert.Single(result.Errors);
        Assert.Contains(Folder + "bad.png", error);
    }

    [Fact]
    public void PrepareImages_covers_override_op_tests_and_patch_steps()
    {
        var added = Fake(11);
        var patched = Fake(12);
        var definition = DefinitionWithOverrides();
        var inFile = new Dictionary<string, byte[]>
        {
            [Folder + "base.png"] = Fake(10),
            [Folder + "added.png"] = added,
            [Folder + "patch.png"] = patched
            // replaced.png is absent from the file
        };

        var result = SuiteJson.PrepareImages(definition, inFile, PathFor);

        Assert.True(result.Ok);
        var ops = definition.Overrides[0].Ops;
        Assert.Equal(PathFor(added), ops[0].Test!.Walkthrough.Steps[1].Image);
        Assert.Null(ops[1].Test!.Walkthrough.Steps[0].Image);
        var patchSteps = (JsonArray)ops[2].Set!["walkthrough"]!["steps"]!;
        Assert.Equal(PathFor(patched), (string)patchSteps[0]!["image"]!);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("base", warning);
        Assert.Contains("step 1", warning);
        Assert.Contains(Folder + "replaced.png", warning);
    }

    [Fact]
    public void PrepareImages_clears_a_patch_step_picture_that_is_absent_from_the_file()
    {
        var definition = DefinitionWithOverrides();

        var result = SuiteJson.PrepareImages(definition, new Dictionary<string, byte[]>(), _ => null);

        Assert.True(result.Ok);
        var patchSteps = (JsonArray)definition.Overrides[0].Ops[2].Set!["walkthrough"]!["steps"]!;
        Assert.False(((JsonObject)patchSteps[0]!).ContainsKey("image"));
        Assert.Equal(4, result.Warnings.Count);
        Assert.Empty(SuiteJson.ImagesOf(definition));
    }
}
