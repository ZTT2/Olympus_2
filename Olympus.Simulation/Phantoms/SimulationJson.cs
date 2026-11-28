using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms;

/// <summary>Thrown when a file uses a schema version newer than this build reads.</summary>
public sealed class SchemaVersionException(string message) : Exception(message);

/// <summary>Shared System.Text.Json settings for simulation definitions: camelCase, indented with LF, nulls left out, Vec3 as [x, y, z].</summary>
public static class SimulationJson
{
    /// <summary>The options every simulation definition reader and writer uses.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    /// <summary>Serialises <paramref name="value"/> with <see cref="Options"/>; output ends with a newline.</summary>
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options) + "\n";

    /// <summary>
    /// Reads <c>schemaVersion</c> from the root object and refuses a version newer than <paramref name="current"/>, naming both;
    /// a missing or non-positive version is invalid data.
    /// </summary>
    public static void CheckSchemaVersion(string json, int current, string what)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = false });
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"This {what} file is not valid JSON: {e.Message}", e);
        }
        int found;
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("schemaVersion", out JsonElement v)
                || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out found))
                throw new InvalidDataException($"This {what} file has no integer 'schemaVersion'.");
        }
        if (found < 1) throw new InvalidDataException($"This {what} file has schema version {found}; versions start at 1.");
        if (found > current)
            throw new SchemaVersionException(
                $"This {what} uses schema version {found}, but this version of Olympus reads schema version {current} at most. Update Olympus to open it.");
    }

    /// <summary>Deserialises <paramref name="json"/> as <typeparamref name="T"/>; throws <see cref="InvalidDataException"/> on malformed content.</summary>
    public static T Read<T>(string json, string what) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException($"This {what} file is empty.");
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new InvalidDataException($"This {what} file could not be read: {e.Message}", e);
        }
    }

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            IndentSize = 2,
            NewLine = "\n",
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            AllowOutOfOrderMetadataProperties = true,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        o.Converters.Add(new Vec3ArrayConverter());
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        o.MakeReadOnly(populateMissingResolver: true);
        return o;
    }

    /// <summary>Writes a <see cref="Vec3"/> as a three-number array (mm).</summary>
    private sealed class Vec3ArrayConverter : JsonConverter<Vec3>
    {
        public override Vec3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("A vector is an array [x, y, z].");
            Span<double> v = stackalloc double[3];
            for (int i = 0; i < 3; i++)
            {
                if (!reader.Read() || reader.TokenType != JsonTokenType.Number) throw new JsonException("A vector has three numbers.");
                v[i] = reader.GetDouble();
            }
            if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray) throw new JsonException("A vector has exactly three numbers.");
            return new Vec3(v[0], v[1], v[2]);
        }

        /// <summary>Writes the array on one line ("[x, y, z]") so indented files stay short; numbers in shortest round-trip form.</summary>
        public override void Write(Utf8JsonWriter writer, Vec3 value, JsonSerializerOptions options)
        {
            if (!double.IsFinite(value.X) || !double.IsFinite(value.Y) || !double.IsFinite(value.Z))
                throw new JsonException("A vector must have finite components.");
            writer.WriteRawValue($"[{Num(value.X)}, {Num(value.Y)}, {Num(value.Z)}]");
        }

        private static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }
}

/// <summary>Registry key rules shared by synthetic phantoms and simulated units.</summary>
public static class RegistryKeys
{
    /// <summary>Checks a key (lower-case letters, digits and '-') and version (≥ 1); throws <see cref="InvalidDataException"/>.</summary>
    public static void CheckKey(string key, int version, string what)
    {
        if (string.IsNullOrEmpty(key) || !key.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            throw new InvalidDataException($"The {what} key '{key}' must use lower-case letters, digits and '-' only.");
        if (version < 1) throw new InvalidDataException($"The {what} '{key}' has version {version}; versions start at 1.");
    }

    /// <summary>Splits <c>key@version</c>; throws <see cref="ArgumentException"/> when the text is not in that form.</summary>
    public static (string Key, int Version) Parse(string keyAtVersion)
    {
        ArgumentNullException.ThrowIfNull(keyAtVersion);
        int at = keyAtVersion.LastIndexOf('@');
        if (at <= 0 || !int.TryParse(keyAtVersion.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int version))
            throw new ArgumentException($"'{keyAtVersion}' is not of the form key@version (e.g. water-200@1).", nameof(keyAtVersion));
        return (keyAtVersion[..at], version);
    }
}

/// <summary>Reads and writes synthetic phantom definitions.</summary>
public static class PhantomJson
{
    /// <summary>The schema version this build writes and the newest it reads.</summary>
    public const int CurrentSchemaVersion = 1;

    private const string What = "synthetic phantom";

    /// <summary>Serialises a phantom definition.</summary>
    public static string Write(PhantomDefinition phantom) => SimulationJson.Write(phantom);

    /// <summary>Reads and validates a phantom definition; refuses a newer schema version (<see cref="SchemaVersionException"/>).</summary>
    public static PhantomDefinition Read(string json)
    {
        SimulationJson.CheckSchemaVersion(json, CurrentSchemaVersion, What);
        PhantomDefinition d = SimulationJson.Read<PhantomDefinition>(json, What);
        d.Validate();
        return d;
    }
}
