using System.Text;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// Serves the browser client (the Avalonia WebAssembly publish output) at <c>/app/</c>, on the same origin as the API, so the page
/// needs no CORS setting. A file the publish compressed is sent as its <c>.br</c> (else <c>.gz</c>) copy when the browser takes
/// that encoding, with the original file's content type (<c>application/wasm</c> for <c>.wasm</c>). A path with no file extension
/// that is not a file gets the page (single-page fallback); a missing file with an extension is 404. The page itself is sent with
/// <c>&lt;base href="/app/"&gt;</c>, so its relative script paths work from any such path. The folder is
/// <see cref="SyncOptions.BrowserAppFolder"/>; with no <c>index.html</c> there, <c>/app</c> is not served.
/// </summary>
public static class BrowserApp
{
    public const string RequestPath = "/app";
    private const string Index = "index.html";

    /// <summary>The folder the service serves at <c>/app</c>: the setting, else <c>browser</c> beside the service's own files.</summary>
    public static string FolderOf(SyncOptions options) =>
        Path.GetFullPath(string.IsNullOrWhiteSpace(options.BrowserAppFolder) ? Path.Combine(AppContext.BaseDirectory, "browser") : options.BrowserAppFolder);

    /// <summary>Adds the <c>/app</c> files when the folder has a page; logs what it did.</summary>
    public static void UseBrowserApp(this WebApplication app)
    {
        var folder = FolderOf(app.Services.GetRequiredService<IOptions<SyncOptions>>().Value);
        if (!File.Exists(Path.Combine(folder, Index)))
        {
            app.Logger.LogInformation("No browser client in {Folder}: /app is not served.", folder);
            return;
        }

        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".wasm"] = "application/wasm";
        types.Mappings[".map"] = "application/json";
        var files = new PhysicalFileProvider(folder);
        var contentTypes = new EncodedTypeProvider(types);

        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (!path.StartsWithSegments(RequestPath, StringComparison.Ordinal, out var rest))
            {
                await next();
                return;
            }
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
            }
            if (!rest.HasValue)
            {
                context.Response.Redirect(RequestPath + "/" + context.Request.QueryString, permanent: false);
                return;
            }

            var relative = rest.Value!.TrimStart('/');
            var file = relative.Length == 0 ? null : files.GetFileInfo(relative);
            if (file is { Exists: true, IsDirectory: false } && !relative.Equals(Index, StringComparison.OrdinalIgnoreCase))
            {
                if (!contentTypes.TryGetContentType(relative, out _))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                // The precompressed copy, when the browser takes its encoding.
                var accepts = context.Request.Headers.AcceptEncoding.ToString();
                foreach (var (encoding, suffix) in new[] { ("br", ".br"), ("gzip", ".gz") })
                    if (accepts.Contains(encoding, StringComparison.OrdinalIgnoreCase) && files.GetFileInfo(relative + suffix).Exists)
                    {
                        context.Request.Path = RequestPath + "/" + relative + suffix;
                        break;
                    }
                context.Response.Headers.Vary = "Accept-Encoding";
                await next();
                return;
            }

            // The page: for /app/, for index.html, and for any path with no file extension (single-page fallback).
            if (relative.Length > 0 && !relative.Equals(Index, StringComparison.OrdinalIgnoreCase) && Path.HasExtension(relative))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            var page = await File.ReadAllTextAsync(Path.Combine(folder, Index), context.RequestAborted);
            var head = page.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
            if (head >= 0) page = page.Insert(head + "<head>".Length, $"<base href=\"{RequestPath}/\" />");
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache";
            await context.Response.WriteAsync(page, Encoding.UTF8, context.RequestAborted);
        });

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            RequestPath = RequestPath,
            ContentTypeProvider = contentTypes,
            OnPrepareResponse = ctx =>
            {
                var name = ctx.File.Name;
                if (name.EndsWith(".br", StringComparison.Ordinal)) ctx.Context.Response.Headers.ContentEncoding = "br";
                else if (name.EndsWith(".gz", StringComparison.Ordinal)) ctx.Context.Response.Headers.ContentEncoding = "gzip";
                // The page's other files are checked again on each visit (ETag), so a new build is picked up at once.
                ctx.Context.Response.Headers.CacheControl = "no-cache";
            }
        });
        app.Logger.LogInformation("Browser client served at {Path}/ from {Folder}.", RequestPath, folder);
    }

    /// <summary>The content type of a file, or of the file its <c>.br</c> / <c>.gz</c> copy holds.</summary>
    private sealed class EncodedTypeProvider(FileExtensionContentTypeProvider inner) : IContentTypeProvider
    {
        public bool TryGetContentType(string subpath, out string contentType)
        {
            if (subpath.EndsWith(".br", StringComparison.Ordinal)) subpath = subpath[..^3];
            else if (subpath.EndsWith(".gz", StringComparison.Ordinal)) subpath = subpath[..^3];
            return inner.TryGetContentType(subpath, out contentType!);
        }
    }
}
