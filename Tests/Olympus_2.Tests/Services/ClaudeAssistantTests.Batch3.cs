using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Assistant;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Privacy;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>
/// Batch 3 users of the Claude assistant that need a key on the computer: the picture call (B3.29, B3.32), Read Nameplate… and the second
/// reader at Sign (B3.31). In this class because they swap the client's static store and handler.
/// </summary>
public partial class ClaudeAssistantTests
{
    [Fact]
    public async Task A_picture_goes_as_a_new_jpeg_beside_the_scrubbed_question()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("""{"kinds": []}"""));
        await WithClient(true, handler, async () =>
        {
            var answer = await ClaudeClient.AskAboutPictureAsync("system", "Read it. Patient: Jane Doe", PatientDetailScanTests.Png(), "plate.png", 100,
                TimeSpan.FromSeconds(5), cancel: TestContext.Current.CancellationToken);
            Assert.Contains("kinds", answer);
        });

        var body = JsonNode.Parse(Assert.Single(handler.Requests).Body)!;
        var content = body["messages"]![0]!["content"]!.AsArray();
        Assert.Equal("image", content[0]!["type"]!.GetValue<string>());
        Assert.Equal("image/jpeg", content[0]!["source"]!["media_type"]!.GetValue<string>());
        var jpeg = Convert.FromBase64String(content[0]!["source"]!["data"]!.GetValue<string>());
        Assert.Equal([0xFF, 0xD8], jpeg[..2]);
        Assert.DoesNotContain("Jane", content[1]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_picture_check_is_off_until_turned_on_and_needs_a_key()
    {
        await WithClient(false, null, () =>
        {
            Assert.False(ClaudeClient.ChecksAttachedPictures);
            ClaudeClient.SetChecksAttachedPictures(true);
            Assert.False(ClaudeClient.ChecksAttachedPictures);   // no key yet
            ClaudeClient.Save(TestKey, null);
            Assert.True(ClaudeClient.ChecksAttachedPictures);
            ClaudeClient.SetChecksAttachedPictures(false);
            Assert.False(ClaudeClient.ChecksAttachedPictures);
            return Task.CompletedTask;
        });
    }

    [AvaloniaFact]
    public async Task A_nameplate_photo_is_read_by_Claude_with_a_key_and_explained_without_one()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Plate Site", "SN-PLATE");
        var folder = Directory.CreateTempSubdirectory("olympus-b332-").FullName;
        try
        {
            var photo = Path.Combine(folder, "plate.png");
            File.WriteAllBytes(photo, PatientDetailScanTests.Png());
            await WithClient(false, null, async () =>
            {
                var editor = new UnitEditorViewModel(new DialogManager(), site, unit);
                await editor.ReadNameplateFileAsync(photo);
                Assert.Contains("can't read text in a photo", editor.NameplateMessage);
                Assert.Empty(editor.NameplateFindings);

                var pdf = Path.Combine(folder, "plate.pdf");
                File.WriteAllBytes(pdf, PatientDetailScanTests.ReportPdf("Serial No.: 55-123", "Model No. 7001"));
                await editor.ReadNameplateFileAsync(pdf);
                Assert.Contains(editor.NameplateFindings, r => r.Finding.Field == NameplateField.SerialNumber && r.Value == "55-123");
                Assert.False(editor.CanReadNameplateWithClaude);
            });

            var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("""{"serialNumber": "SN-PLATE", "manufactureDate": "2018-11"}"""));
            await WithClient(true, handler, async () =>
            {
                var editor = new UnitEditorViewModel(new DialogManager(), site, unit);
                await editor.ReadNameplateFileAsync(photo);
                Assert.Equal(2, editor.NameplateFindings.Count);
                Assert.All(editor.NameplateFindings, r => Assert.True(r.IsUsed));
                editor.UseNameplateCommand.Execute(null);
                Assert.Equal(new DateTime(2018, 11, 1), editor.ManufactureDate);
            });
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [AvaloniaFact]
    public async Task The_second_reader_shows_with_a_key_sends_the_history_and_never_blocks_signing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Reader Site", "SN-READ");
        Olympus_2.Models.Testing.TestResult Row(double value, string status = TestStatus.Pass, string? note = null) => new()
        {
            TestId = "hvl", TestName = "Half-value layer", ResultValue = value, ResultUnit = "mm Al", Status = status, LimitMin = 2.5, Notes = note, Decimals = 1
        };
        TestManager.SaveSession(new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality!, TestDate = new DateTime(2025, 3, 1), Status = TestSession.Complete, OverallResult = "Pass",
            Results = { Row(3.4) }
        });
        var current = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality!, TestDate = new DateTime(2026, 3, 1), Status = TestSession.Complete, OverallResult = "Pass",
            Results = { Row(2.6, note: "Patient name: Jane Doe was on the table") }
        };
        TestManager.SaveSession(current);

        await WithClient(false, null, () =>
        {
            Assert.Null(new SignTestViewModel(new DialogManager(), current).SecondReader);
            return Task.CompletedTask;
        });

        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("""[{"test": "half-value layer", "question": "The HVL fell from 3.4 to 2.6 mm Al. Was the filter changed?"}]"""));
        await WithClient(true, handler, async () =>
        {
            var signer = new SignTestViewModel(new DialogManager(), current);
            var reader = Assert.IsType<SecondReaderViewModel>(signer.SecondReader);
            await reader.AskClaudeCommand.ExecuteAsync(null);
            var question = Assert.Single(reader.Questions);
            Assert.Equal("Half-value layer", question.TestName);
            Assert.Contains("1 question", reader.Message);
            Assert.True(signer.SignCommand.CanExecute(null));
        });

        var sent = JsonNode.Parse(Assert.Single(handler.Requests).Body)!["messages"]![0]!["content"]!.GetValue<string>();
        Assert.Contains("2025-03-01 3.4 mm Al Pass", sent);
        Assert.Contains("limits at least 2.5 mm Al", sent);
        Assert.DoesNotContain("Jane", sent);
        Assert.DoesNotContain("SN-READ", sent);
        Assert.DoesNotContain("Reader Site", sent);
    }

    [AvaloniaFact]
    public async Task A_failed_second_reading_says_signing_goes_on()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Offline Site", "SN-OFF");
        var session = new TestSession { UnitId = unit.id!.Value, UnitType = unit.Modality!, Status = TestSession.Complete, OverallResult = "Pass" };
        TestManager.SaveSession(session);
        await WithClient(true, null, async () =>
        {
            var reader = new SignTestViewModel(new DialogManager(), session).SecondReader!;
            await reader.AskClaudeCommand.ExecuteAsync(null);
            Assert.Empty(reader.Questions);
            Assert.Contains("you can sign as before", reader.Message);
        });
    }
}
