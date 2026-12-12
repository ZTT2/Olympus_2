using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// The reference PDF of a test report template (RPT.11): a page of a company PDF drawn faintly over the designer's sheets to align blocks,
/// margins and fonts against it. Kept on this computer only (a local <c>AppSettings</c> key per template); never published with the
/// template, never synced.
/// </summary>
/// <param name="Path">The PDF file on this computer.</param>
/// <param name="Page">The page drawn, from 1.</param>
/// <param name="Opacity">How strongly it is drawn, from <see cref="TemplateUnderlays.MinOpacity"/> to <see cref="TemplateUnderlays.MaxOpacity"/>.</param>
/// <param name="Show">False hides it without forgetting it.</param>
public sealed record TemplateUnderlay(string Path, int Page, double Opacity, bool Show);

/// <summary>Reads and stores the reference PDF of a template on this computer (RPT.11).</summary>
public static class TemplateUnderlays
{
    /// <summary>The start of the local <c>AppSettings</c> key; the template id follows. Not in the synced keys, so it stays on this computer.</summary>
    public const string KeyPrefix = "ReportTemplateUnderlay.";

    /// <summary>The opacity a newly chosen reference PDF gets.</summary>
    public const double DefaultOpacity = 0.35;

    /// <summary>The faintest opacity.</summary>
    public const double MinOpacity = 0.1;

    /// <summary>The strongest opacity.</summary>
    public const double MaxOpacity = 0.9;

    /// <summary>The key of a template.</summary>
    public static string KeyFor(int templateId) => KeyPrefix + templateId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The stored reference PDF of a template; null when none is stored or it cannot be read.</summary>
    public static TemplateUnderlay? Read(int templateId)
    {
        try
        {
            return Parse(AppSettings.Get(KeyFor(templateId)));
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return null;
        }
    }

    /// <summary>Stores the reference PDF of a template on this computer; null forgets it.</summary>
    public static void Save(int templateId, TemplateUnderlay? underlay)
    {
        using var connection = Db.Open();
        if (underlay is null) AppSettings.Remove(connection, KeyFor(templateId));
        else AppSettings.Set(connection, KeyFor(templateId), Write(underlay));
    }

    /// <summary>The stored JSON as a reference PDF, with the page and opacity kept in range; null for no text or text that is not one.</summary>
    public static TemplateUnderlay? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o || o["path"]?.GetValue<string>() is not { Length: > 0 } path) return null;
            var page = o["page"] is JsonValue p && p.TryGetValue<int>(out var n) ? n : 1;
            var opacity = o["opacity"] is JsonValue v && v.TryGetValue<double>(out var d) ? d : DefaultOpacity;
            var show = o["show"] is not JsonValue s || !s.TryGetValue<bool>(out var b) || b;
            return new TemplateUnderlay(path, Math.Max(1, page), ClampOpacity(opacity), show);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The JSON that is stored.</summary>
    public static string Write(TemplateUnderlay underlay) => new JsonObject
    {
        ["path"] = underlay.Path,
        ["page"] = Math.Max(1, underlay.Page),
        ["opacity"] = ClampOpacity(underlay.Opacity),
        ["show"] = underlay.Show,
    }.ToJsonString();

    /// <summary>The opacity kept between <see cref="MinOpacity"/> and <see cref="MaxOpacity"/>.</summary>
    public static double ClampOpacity(double opacity) => double.IsNaN(opacity) ? DefaultOpacity : Math.Clamp(opacity, MinOpacity, MaxOpacity);
}
