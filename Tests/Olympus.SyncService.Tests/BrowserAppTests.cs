using System.Net;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The browser client's files at <c>/app/</c> (<see cref="Endpoints.BrowserApp"/>): the page, <c>.wasm</c> files as
/// <c>application/wasm</c>, their precompressed copies when the browser takes the encoding, and the single-page fallback.
/// </summary>
public sealed class BrowserAppTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-browser-app-" + Guid.NewGuid().ToString("N"));
    private readonly ServiceFixture _s;

    public BrowserAppTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "_framework"));
        File.WriteAllText(Path.Combine(_folder, "index.html"), "<!DOCTYPE html><html><head><title>t</title></head><body><script src=\"./main.js\"></script></body></html>");
        File.WriteAllText(Path.Combine(_folder, "main.js"), "console.log('main');");
        File.WriteAllBytes(Path.Combine(_folder, "_framework", "App.abc123.wasm"), [0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00]);
        File.WriteAllBytes(Path.Combine(_folder, "_framework", "App.abc123.wasm.br"), [0x0b, 0x03, 0x80, 0x00]);
        File.WriteAllBytes(Path.Combine(_folder, "_framework", "Plain.wasm"), [0x00, 0x61, 0x73, 0x6d]);
        _s = new ServiceFixture(settings => settings["Sync:BrowserAppFolder"] = _folder);
    }

    public void Dispose()
    {
        _s.Dispose();
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private Task<HttpResponseMessage> GetAsync(string url, string? acceptEncoding = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (acceptEncoding is not null) request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);
        return _s.Client.SendAsync(request);
    }

    [Theory]
    [InlineData("/app/")]
    [InlineData("/app/index.html")]
    [InlineData("/app/messages")]   // a page path with no file extension gets the page
    public async Task The_page_is_served_as_html_with_its_base_path(string url)
    {
        var response = await GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
        var page = await response.Content.ReadAsStringAsync();
        Assert.Contains("<head><base href=\"/app/\" />", page);
        Assert.Contains("./main.js", page);
    }

    [Fact]
    public async Task App_with_no_slash_goes_to_the_page()
    {
        var response = await GetAsync("/app");   // the test client follows the redirect
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("/app/", response.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task A_wasm_file_is_served_as_application_wasm()
    {
        var response = await GetAsync("/app/_framework/Plain.wasm", "gzip, deflate, br");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/wasm", response.Content.Headers.ContentType!.MediaType);
        Assert.Empty(response.Content.Headers.ContentEncoding);   // it has no compressed copy
        Assert.Equal(new byte[] { 0x00, 0x61, 0x73, 0x6d }, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task A_browser_that_takes_brotli_gets_the_precompressed_copy_with_the_wasm_type()
    {
        var response = await GetAsync("/app/_framework/App.abc123.wasm", "gzip, deflate, br");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/wasm", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(new[] { "br" }, response.Content.Headers.ContentEncoding);
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        Assert.Equal(new byte[] { 0x0b, 0x03, 0x80, 0x00 }, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task A_browser_that_does_not_take_brotli_gets_the_plain_file()
    {
        var response = await GetAsync("/app/_framework/App.abc123.wasm", "identity");

        Assert.Empty(response.Content.Headers.ContentEncoding);
        Assert.Equal(8, (await response.Content.ReadAsByteArrayAsync()).Length);
    }

    [Theory]
    [InlineData("/app/_framework/Missing.wasm")]
    [InlineData("/app/../appsettings.json")]
    [InlineData("/app/%2e%2e/appsettings.json")]
    public async Task A_missing_file_or_a_path_out_of_the_folder_is_not_found(string url)
    {
        var response = await GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_files_need_no_token_and_the_api_still_does()
    {
        Assert.Equal(HttpStatusCode.OK, (await GetAsync("/app/main.js")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/client/conversations")).StatusCode);
    }

    [Fact]
    public async Task With_no_page_in_the_folder_app_is_not_served()
    {
        using var empty = new ServiceFixture(settings => settings["Sync:BrowserAppFolder"] = Path.Combine(_folder, "_framework"));
        var response = await empty.Client.GetAsync("/app/");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
