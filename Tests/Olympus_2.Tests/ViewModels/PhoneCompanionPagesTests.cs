using System.Text;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Data Entry from the phone companion (item 23): the input pages are listed and a cell typed on the phone goes through the cell's own path.</summary>
public class PhoneCompanionPagesTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static RemoteHttpRequest Request(string method, string path, object? body = null, string? token = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        if (token is not null) headers["authorization"] = "Bearer " + token;
        var text = body is null ? string.Empty : JsonSerializer.Serialize(body, Json);
        return new RemoteHttpRequest(method, path, headers, text) { BodyBytes = Encoding.UTF8.GetBytes(text) };
    }

    private static async Task<(int Status, JsonElement Json)> Send(PhoneCompanionServer server, RemoteHttpRequest request)
    {
        var text = Encoding.UTF8.GetString(await server.RouteAsync(request, TestContext.Current.CancellationToken));
        var body = text[(text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
        return (int.Parse(text.AsSpan(9, 3)), body.StartsWith('{') ? JsonDocument.Parse(body).RootElement.Clone() : default);
    }

    [AvaloniaFact]
    public async Task The_phone_lists_the_input_pages_and_fills_their_cells_with_the_same_checks()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = TestSessionEditorPagesTests.Open(site, unit, TestSessionEditorPagesTests.Suite(), TestSessionEditorPagesTests.Session());
        editor.PhoneListens = false;
        editor.StartPhoneCommand.Execute(null);
        var server = editor.PhoneServer!;
        var token = (await Send(server, Request("POST", "/api/pair", new { code = server.Pairing.Code }))).Json.GetProperty("token").GetString();

        var snapshot = (await Send(server, Request("GET", "/api/session", token: token))).Json;
        var page = snapshot.GetProperty("pages")[0];
        Assert.Equal("Page", page.GetProperty("name").GetString());
        Assert.Equal(4, page.GetProperty("tables")[0].GetProperty("columns").GetArrayLength());
        var cell = page.GetProperty("cells")[0].GetProperty("key").GetString();

        var (status, json) = await Send(server, Request("POST", "/api/cell", new { key = cell, value = "12" }, token));
        Assert.Equal(200, status);
        Assert.Equal("12", editor.InputPages[0].Cells[0].Text);
        Assert.Equal("12", json.GetProperty("page").GetProperty("cells")[0].GetProperty("value").GetString());

        // Refused like a typed value: the cell keeps 12.
        Assert.Equal(400, (await Send(server, Request("POST", "/api/cell", new { key = cell, value = "abc" }, token))).Status);
        Assert.Equal("12", editor.InputPages[0].Cells[0].Text);
        Assert.Equal(400, (await Send(server, Request("POST", "/api/cell", new { key = "@nope.c", value = "1" }, token))).Status);
        Assert.Equal(401, (await Send(server, Request("POST", "/api/cell", new { key = cell, value = "1" }))).Status);

        // A value from the phone is one undo step like one typed here.
        editor.UndoCommand.Execute(null);
        Assert.Null(editor.InputPages[0].Cells[0].Text);
    }
}
