using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace Olympus_2.Services.Sync;

/// <summary>
/// File paths on the wire (design OLY-19 §7 "paths are local too", F3, F12; D162). A catalogue folder rule
/// (<c>Reports/{UnitID}</c>, <c>Images/{UnitID}/{Uid}</c>, <c>Sites/{SiteName}_{State}[_{hex8}]</c>) has a <b>folder</b>: its
/// leading segments that are plain text or a single <c>{Column}</c>; the rest is a name pattern. An installation sends a
/// stored path as its <b>tail</b> after the folder it builds from its own row values, with the file's SHA-256 and size, and
/// the receiver puts the tail under the folder it builds from <i>its</i> row values. So local row IDs in folder names never
/// leave an installation, and names keep whatever form the app gave them (a unit photo's name, a resource's subfolder).
/// <list type="bullet">
/// <item>Wire form: <c>{"path": tail, "sha256": hex, "size": n}</c>; <c>{"path": ""}</c> for a column that holds the folder
/// itself (<c>ImageSeries.Folder</c>); <c>{"text": stored}</c> for a path outside the Assets folder, kept as text only (§7: shown
/// as missing elsewhere).</item>
/// <item>A tail is untrusted: rooted, <c>..</c>, a drive or a backslash makes the change invalid, so a pulled path can never
/// point outside its folder.</item>
/// </list>
/// Bytes move in Stage 4: here a pulled file is registered in <c>SyncAttachments</c> as <c>Missing</c> with its hash.
/// </summary>
internal static class SyncPaths
{
    /// <summary>The folder segments of a rule: plain text, or a column name in braces (<c>{UnitID}</c>, <c>{Uid}</c>, <c>{ID}</c>).</summary>
    public static IReadOnlyList<string> FolderSegments(string rule)
    {
        var result = new List<string>();
        foreach (var segment in rule.Split('/'))
        {
            var placeholder = segment.Length > 2 && segment[0] == '{' && segment[^1] == '}' && segment.IndexOf('{', 1) < 0;
            var plain = segment.IndexOfAny(['{', '[']) < 0;
            if (placeholder && segment is "{file}" or "{n}") break;
            if (!placeholder && !plain) break;
            result.Add(segment);
        }

        return result;
    }

    /// <summary>
    /// The folder of <paramref name="rule"/> with this installation's values (asset-relative, '/' separated), or null when a
    /// value it needs is missing. <paramref name="value"/> gives a column's local value (<c>Uid</c> and <c>ID</c> included).
    /// </summary>
    public static string? Folder(string rule, Func<string, object?> value)
    {
        var parts = new List<string>();
        foreach (var segment in FolderSegments(rule))
        {
            if (segment[0] != '{')
            {
                parts.Add(segment);
                continue;
            }

            var v = value(segment[1..^1]);
            var text = v is null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(text) || !IsSafeSegment(text)) return null;
            parts.Add(text);
        }

        return string.Join('/', parts);
    }

    /// <summary>The asset-relative form of a stored path ('/' separated), or null when it is not under the Assets folder.</summary>
    public static string? AssetRelative(string stored, string assetsRoot)
    {
        var normalized = stored.Replace('\\', '/');
        if (!Path.IsPathFullyQualified(stored) && !(normalized.Length > 1 && normalized[1] == ':') && !normalized.StartsWith('/'))
            return normalized.TrimStart('/');
        // A full path: inside this installation's Assets folder, or a ".../Assets/..." path written on another computer.
        var root = assetsRoot.Replace('\\', '/').TrimEnd('/') + "/";
        if (normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return normalized[root.Length..];
        var marker = normalized.LastIndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
        return marker >= 0 ? normalized[(marker + "/Assets/".Length)..] : null;
    }

    /// <summary>The wire form of <paramref name="stored"/> (see the class summary).</summary>
    public static JsonObject? ToWire(string? stored, string? folder, string assetsRoot, Func<string, (string Sha256, long Size)?> hashOf)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        if (AssetRelative(stored, assetsRoot) is not { } relative) return new JsonObject { ["text"] = stored };
        string tail;
        if (folder is not null && string.Equals(relative, folder, StringComparison.Ordinal)) tail = "";
        else if (folder is not null && relative.StartsWith(folder + "/", StringComparison.Ordinal)) tail = relative[(folder.Length + 1)..];
        else tail = relative[(relative.LastIndexOf('/') + 1)..];   // not where the rule puts it: the name alone

        var wire = new JsonObject { ["path"] = tail };
        if (tail.Length > 0 && hashOf(stored) is { } hash)
        {
            wire["sha256"] = hash.Sha256;
            wire["size"] = hash.Size;
        }

        return wire;
    }

    /// <summary>A pulled file reference.</summary>
    public sealed record WireFile(string? Tail, string? Text, string? Sha256, long? Size);

    /// <summary>Reads a wire path; throws <see cref="FormatException"/> for an unsafe tail or a malformed value.</summary>
    public static WireFile? FromWire(JsonNode? node)
    {
        switch (node)
        {
            case null: return null;
            case JsonObject o when o["text"] is JsonValue t && t.TryGetValue<string>(out var text):
                return new WireFile(null, text, null, null);
            case JsonObject o when o["path"] is JsonValue p && p.TryGetValue<string>(out var tail):
                if (tail.Length > 0 && !IsSafeTail(tail)) throw new FormatException("A pulled file path leaves its folder.");
                var sha = o["sha256"] is JsonValue h && h.TryGetValue<string>(out var hex) ? hex : null;
                if (sha is not null && (sha.Length != 64 || !sha.All(Uri.IsHexDigit))) throw new FormatException("A pulled file hash is not SHA-256.");
                long? size = o["size"] is JsonValue s && s.TryGetValue<long>(out var n) && n >= 0 ? n : null;
                return new WireFile(tail, null, sha, size);
            default:
                throw new FormatException("A pulled file path has the wrong shape.");
        }
    }

    /// <summary>The local stored path for a pulled file under <paramref name="folder"/>.</summary>
    public static string? Local(WireFile file, string? folder) =>
        file.Text ?? (folder is null ? file.Tail : file.Tail!.Length == 0 ? folder : folder + "/" + file.Tail);

    /// <summary>
    /// A name in <paramref name="relative"/>'s folder that no other file takes: the same name, or <c>name (2).ext</c>, …
    /// (§7: a same-named file with a different hash gets a unique name). <paramref name="taken"/> says whether a path holds
    /// another file.
    /// </summary>
    public static string Unique(string relative, Func<string, bool> taken)
    {
        if (!taken(relative)) return relative;
        var slash = relative.LastIndexOf('/');
        var dir = slash < 0 ? "" : relative[..(slash + 1)];
        var name = relative[(slash + 1)..];
        var ext = Path.GetExtension(name);
        var stem = name[..^ext.Length];
        for (var i = 2; ; i++)
        {
            var candidate = $"{dir}{stem} ({i.ToString(CultureInfo.InvariantCulture)}){ext}";
            if (!taken(candidate)) return candidate;
        }
    }

    /// <summary>A relative tail with no way out of its folder: no root, drive, backslash, empty, "." or ".." segment.</summary>
    public static bool IsSafeTail(string tail) =>
        !tail.Contains('\\') && !tail.Contains(':') && !tail.StartsWith('/') && tail.Split('/').All(IsSafeSegment);

    private static bool IsSafeSegment(string segment) =>
        segment.Length > 0 && segment != "." && segment != ".." && segment.IndexOfAny(['/', '\\', ':', '\0']) < 0;
}
