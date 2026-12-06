using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using TypstInterop;
using TypstInterop.Models;

namespace Olympus_2.Services;

/// <summary>One Typst error, at a line of the text the user wrote (1-based; 0 when Typst gives no place).</summary>
public sealed record TypstError(int Line, int Column, string Message)
{
    /// <summary>"Line 5: unclosed delimiter", or the message alone when there is no line.</summary>
    public string Text => Line > 0 ? $"Line {Line}: {Message}" : Message;
}

/// <summary>A Typst text drawn as pages (PNG files, top to bottom), or the errors that stopped it.</summary>
public sealed record TypstResult(IReadOnlyList<byte[]> Pages, IReadOnlyList<TypstError> Errors)
{
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>
/// Draws a CBT text written in Typst (glossary: CBT text format) as white pages, with the Typst engine inside Olympus (TypstInterop,
/// D288). Each page is one A4-wide sheet whose height follows its text. Only Typst's own fonts are used and no packages are
/// fetched, so a text looks the same on every computer and needs no internet. Files attached to the text can be used by their file
/// name (<c>#image("chart.png")</c>). Results are kept for the last few texts, so a page redraws at once. Safe to call from any
/// thread; one text is drawn at a time.
/// </summary>
public static class TypstRenderer
{
    /// <summary>The page set-up put before the user's text (one line, so error lines shift by exactly one).</summary>
    private const string Preamble =
        "#set page(width: 21cm, height: auto, margin: (x: 2cm, y: 1.6cm)); #set text(size: 11pt); #set par(justify: true)\n";

    private const int CacheSize = 24;
    private const float Ppi = 144;

    private static readonly object Gate = new();
    private static readonly LinkedList<(string Key, TypstResult Result)> Cache = new();
    private static TypstCompiler? _compiler;
    private static string? _unavailable;

    /// <summary>
    /// Draws <paramref name="source"/>. <paramref name="files"/> are (name, path on this computer) pairs the text may use; a missing
    /// file is left out (Typst then names it in an error).
    /// </summary>
    public static TypstResult Render(string? source, IReadOnlyList<(string Name, string Path)>? files = null)
    {
        source ??= string.Empty;
        files ??= [];
        var key = KeyOf(source, files);
        lock (Gate)
        {
            if (Cache.FirstOrDefault(c => c.Key == key) is { Result: not null } hit)
            {
                Cache.Remove(hit);
                Cache.AddFirst(hit);
                return hit.Result;
            }
            var result = Compile(source, files);
            Cache.AddFirst((key, result));
            while (Cache.Count > CacheSize) Cache.RemoveLast();
            return result;
        }
    }

    private static TypstResult Compile(string source, IReadOnlyList<(string Name, string Path)> files)
    {
        if (Compiler() is not { } compiler) return Failed(_unavailable ?? "Typst is not available on this computer.");
        try
        {
            var result = compiler.Compile(c =>
            {
                c.WithSource(Preamble + source).WithFormat(TypstOutputFormat.Png).WithPpi(Ppi);
                foreach (var (name, path) in files)
                    if (File.Exists(path)) c.WithFile(name, File.ReadAllBytes(path));
                return c;
            });
            if (result.IsSuccess) return new TypstResult(result.Outputs.Select(o => o.ToArray()).ToList(), []);
            var errors = result.Errors.Select(e => new TypstError(Math.Max(0, e.Line - 1), e.Column, e.Message)).ToList();
            return errors.Count > 0 ? new TypstResult([], errors) : Failed(result.ErrorMessage ?? "Typst could not draw this text.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            LogService.Warn($"Typst could not draw a CBT text: {ex.Message}");
            return Failed($"Typst could not draw this text: {ex.Message}");
        }
    }

    /// <summary>The one Typst engine, made on first use; null (with the reason kept) when its native part does not load here.</summary>
    private static TypstCompiler? Compiler()
    {
        if (_compiler is not null || _unavailable is not null) return _compiler;
        try
        {
            _compiler = new TypstCompiler(new TypstCompilerOptions
            {
                FontsSource = TypstFontsSource.DefaultOnly,
                PackagesSource = TypstPackagesSource.None
            });
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or TypeInitializationException)
        {
            _unavailable = "Typst is not available on this computer, so Typst texts cannot be shown. Reinstall Olympus.";
            LogService.Error($"The Typst engine did not load: {ex.Message}");
        }
        return _compiler;
    }

    private static TypstResult Failed(string message) => new([], [new TypstError(0, 0, message)]);

    private static string KeyOf(string source, IReadOnlyList<(string Name, string Path)> files)
    {
        var text = new StringBuilder(source);
        foreach (var (name, path) in files)
            text.Append('\0').Append(name).Append('\0').Append(File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
