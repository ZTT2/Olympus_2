using System.Text;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.SimMed;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using ShadUI;
using SkiaSharp;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The phone companion: pairing (one-time code, token), the API handlers against the testing dialog (fill through the
/// reading box, photo saved as a series linked to the session) and refusal without a token or after the dialog closed.
/// In process: requests go straight to the route, no socket is opened.
/// </summary>
public class PhoneCompanionTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static RemoteHttpRequest Request(string method, string path, object? body = null, string? token = null,
        byte[]? bytes = null, string? contentType = null, string? testId = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        if (token is not null) headers["authorization"] = "Bearer " + token;
        if (contentType is not null) headers["content-type"] = contentType;
        if (testId is not null) headers["x-test-id"] = testId;
        var text = body is null ? string.Empty : JsonSerializer.Serialize(body, Json);
        return new RemoteHttpRequest(method, path, headers, text) { BodyBytes = bytes ?? Encoding.UTF8.GetBytes(text) };
    }

    private static (int Status, JsonElement Json) Answer(byte[] response)
    {
        var text = Encoding.UTF8.GetString(response);
        var status = int.Parse(text.AsSpan(9, 3));
        var body = text[(text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
        return (status, body.StartsWith('{') ? JsonDocument.Parse(body).RootElement.Clone() : default);
    }

    private static Task<byte[]> Route(PhoneCompanionServer server, RemoteHttpRequest request) =>
        server.RouteAsync(request, TestContext.Current.CancellationToken);

    private static async Task<string> Pair(PhoneCompanionServer server)
    {
        var (status, json) = Answer(await Route(server, Request("POST", "/api/pair", new { code = server.Pairing.Code })));
        Assert.Equal(200, status);
        return json.GetProperty("token").GetString()!;
    }

    private sealed class FakeHost : IPhoneCompanionHost
    {
        public List<PhoneFill> Fills { get; } = [];
        public List<(int Bytes, string? Test)> Photos { get; } = [];

        public Task<PhoneSessionView> SnapshotAsync() =>
            Task.FromResult(new PhoneSessionView("Annual survey", "CT 1", [new PhoneTest("dose", "1", "Test dose", "Incomplete", [])]));

        public Task<PhoneFillResult> FillAsync(PhoneFill fill)
        {
            Fills.Add(fill);
            return Task.FromResult(new PhoneFillResult(true, "Dose: " + fill.Value, null));
        }

        public Task<string?> AddPhotoAsync(byte[] image, string? testId)
        {
            Photos.Add((image.Length, testId));
            return Task.FromResult<string?>(null);
        }
    }

    [Fact]
    public async Task The_code_pairs_once_then_a_new_code_is_shown()
    {
        using var server = new PhoneCompanionServer(new FakeHost(), new RemotePairing(), listen: false);
        var code = server.Pairing.Code;
        var token = await Pair(server);
        Assert.True(server.Pairing.IsPaired(token));
        Assert.NotEqual(code, server.Pairing.Code);
        Assert.Equal(403, Answer(await Route(server, Request("POST", "/api/pair", new { code }))).Status);
    }

    [Fact]
    public async Task Nothing_is_served_without_a_token()
    {
        var host = new FakeHost();
        using var server = new PhoneCompanionServer(host, new RemotePairing(), listen: false);
        Assert.Equal(401, Answer(await Route(server, Request("GET", "/api/session"))).Status);
        Assert.Equal(401, Answer(await Route(server, Request("GET", "/api/session", token: "0123456789ABCDEF"))).Status);
        Assert.Equal(401, Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 1, value = "2" }))).Status);
        Assert.Equal(401, Answer(await Route(server, Request("POST", "/api/photo", bytes: [1, 2, 3], contentType: "image/jpeg"))).Status);
        Assert.Empty(host.Fills);
        Assert.Empty(host.Photos);
    }

    [Fact]
    public async Task With_a_token_the_session_is_listed_and_values_and_photos_reach_the_dialog()
    {
        var host = new FakeHost();
        using var server = new PhoneCompanionServer(host, new RemotePairing(), listen: false);
        var token = await Pair(server);

        var (status, json) = Answer(await Route(server, Request("GET", "/api/session", token: token)));
        Assert.Equal(200, status);
        Assert.Equal("dose", json.GetProperty("tests")[0].GetProperty("id").GetString());

        Assert.Equal(200, Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 1, value = "2.5" }, token))).Status);
        Assert.Equal(new PhoneFill("dose", "x", 1, "2.5"), Assert.Single(host.Fills));
        Assert.Equal(400, Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 0, value = "1" }, token))).Status);

        Assert.Equal(200, Answer(await Route(server, Request("POST", "/api/photo", token: token, bytes: [1, 2, 3], contentType: "image/jpeg", testId: "dose"))).Status);
        Assert.Equal((3, "dose"), Assert.Single(host.Photos));
        Assert.Equal(400, Answer(await Route(server, Request("POST", "/api/photo", token: token, bytes: [1, 2, 3], contentType: "text/plain"))).Status);
    }

    [Fact]
    public async Task After_close_every_request_is_refused_and_tokens_are_forgotten()
    {
        var host = new FakeHost();
        var server = new PhoneCompanionServer(host, new RemotePairing(), listen: false);
        var token = await Pair(server);
        server.Close();
        Assert.False(server.Pairing.IsPaired(token));
        Assert.Equal(410, Answer(await Route(server, Request("GET", "/api/session", token: token))).Status);
        Assert.Equal(410, Answer(await Route(server, Request("POST", "/api/pair", new { code = server.Pairing.Code }))).Status);
        Assert.Equal(410, Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 1, value = "2" }, token))).Status);
        Assert.Empty(host.Fills);
    }

    [Fact]
    public async Task The_page_is_self_contained()
    {
        using var server = new PhoneCompanionServer(new FakeHost(), new RemotePairing(), listen: false);
        var page = Encoding.UTF8.GetString(await Route(server, Request("GET", "/")));
        Assert.StartsWith("HTTP/1.1 200", page);
        Assert.Contains("capture=\"environment\"", page);
        Assert.DoesNotContain("https://", page);
        Assert.DoesNotContain("src=\"http", page);
    }

    [Fact]
    public void A_photo_sized_request_is_read_within_the_companion_limit()
    {
        var body = new byte[200_000];
        var head = Encoding.ASCII.GetBytes($"POST /api/photo HTTP/1.1\r\nContent-Type: image/jpeg\r\nContent-Length: {body.Length}\r\n\r\n");
        var r = RemoteHttp.TryParse([.. head, .. body], PhoneCompanionServer.MaxRequestBytes)!;
        Assert.Equal(body.Length, r.BodyBytes.Length);
        Assert.Throws<FormatException>(() => RemoteHttp.TryParse([.. head, .. body]));
    }

    // ------------------------------------------------------------------ against the testing dialog

    private static (IDisposable Db, TestSessionEditorViewModel Editor) Open()
    {
        var test = new SuiteTest
        {
            Id = "dose", Name = "Test dose", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
            Kind = SuiteTest.Numeric, Limits = new SuiteLimits { Min = "0", Max = "10" },
            Inputs = { new SuiteInput { Id = "x", Label = "Dose", Unit = "mGy", Readings = "1" } }
        };
        var definition = new SuiteDefinition { Tests = { test } };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
        var (db, site, unit) = Setup();
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2025, 9, 1), "Physicist", assignment);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session) { PhoneListens = false };
        return (db, editor);
    }

    internal static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                bitmap.SetPixel(x, y, new SKColor((byte)(x * 20), (byte)(y * 30), 200));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [AvaloniaFact]
    public async Task A_value_from_the_phone_goes_through_the_reading_box_and_is_evaluated()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.StartPhoneCommand.Execute(null);
        var server = editor.PhoneServer!;
        var token = await Pair(server);

        var (status, json) = Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 1, value = "12" }, token)));
        Assert.Equal(200, status);
        var entry = editor.Tests.Single();
        Assert.Equal("12", entry.Inputs.Single().Readings[0].Value);
        Assert.Equal(TestStatus.Fail, entry.Status);
        Assert.Equal(TestStatus.Fail, json.GetProperty("test").GetProperty("status").GetString());

        Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 1, value = "abc" }, token)));
        Assert.True(entry.Inputs.Single().IsInvalid);

        Assert.Equal(400, Answer(await Route(server, Request("POST", "/api/fill", new { test = "nope", input = "x", reading = 1, value = "1" }, token))).Status);

        var snapshot = Answer(await Route(server, Request("GET", "/api/session", token: token))).Json;
        Assert.Equal("Dose", snapshot.GetProperty("tests")[0].GetProperty("inputs")[0].GetProperty("label").GetString());
    }

    [AvaloniaFact]
    public async Task A_photo_from_the_phone_is_saved_as_a_series_linked_to_the_session_and_test()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.StartPhoneCommand.Execute(null);
        var server = editor.PhoneServer!;
        var token = await Pair(server);

        var (status, _) = Answer(await Route(server, Request("POST", "/api/photo", token: token, bytes: Png(12, 8), contentType: "image/png", testId: "dose")));
        Assert.Equal(200, status);
        var series = Assert.Single(editor.LinkedSeries);
        Assert.Equal(PhonePhoto.ScanSetting, series.ScanSetting);
        Assert.Equal(PhonePhoto.Modality, series.Modality);
        Assert.Equal(1, series.ImageCount);
        Assert.Equal(["dose"], ImageSeriesManager.LinkedTests(series.Id));
        Assert.Equal(1, editor.Tests.Single().ImageCount);

        Assert.Equal(400, Answer(await Route(server, Request("POST", "/api/photo", token: token, bytes: [1, 2, 3], contentType: "image/jpeg"))).Status);
        Assert.Single(editor.LinkedSeries);
    }

    [AvaloniaFact]
    public async Task Closing_the_dialog_ends_pairing()
    {
        var (db, editor) = Open();
        using var _ = db;
        editor.StartPhoneCommand.Execute(null);
        var server = editor.PhoneServer!;
        var token = await Pair(server);

        editor.RequestClose();
        Assert.Null(editor.PhoneServer);
        Assert.False(editor.IsPhoneOn);
        Assert.Equal(410, Answer(await Route(server, Request("POST", "/api/fill", new { test = "dose", input = "x", reading = 1, value = "2" }, token))).Status);
        Assert.Null(editor.Tests.Single().Inputs.Single().Readings[0].Value);
    }

    [Fact]
    public async Task A_phone_photo_is_an_rgb_external_camera_image()
    {
        using var folder = new Olympus_2.Tests.Imaging.TempFolder();
        var file = PhonePhoto.WriteDicom(Png(12, 8), folder.Path, new DateTime(2026, 12, 8, 10, 30, 0))!;
        var scan = await DicomSeriesLoader.ScanAsync([file], null, TestContext.Current.CancellationToken);
        var header = Assert.Single(Assert.Single(scan.Series).Slices);
        Assert.Equal("XC", header.Modality);
        Assert.Equal(PhonePhoto.ScanSetting, header.SeriesDescription);
        Assert.Null(PhonePhoto.WriteDicom([1, 2, 3], folder.Path, DateTime.Now));
    }
}
