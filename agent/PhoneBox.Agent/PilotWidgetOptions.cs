using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// The options the pilot tablet receives for each widget (F02-03). One explicit schema per supported widget type, taken from
/// what the panel's code reads (<c>o.&lt;key&gt;</c> in android/app/src/main/assets/www/widgets): only these keys, only these
/// types, only these enumerated values or numeric ranges. Anything else (unknown keys, strings that are not in an enumeration,
/// URLs, paths, titles, free text, wrong types, out-of-range numbers) is omitted and the panel uses its own default.
/// Nothing here depends on how long a string is or what it looks like.
/// </summary>
internal static class PilotWidgetOptions
{
    private delegate bool Rule(JsonElement v, out object value);

    private static Rule Bool => (JsonElement v, out object value) =>
    {
        value = v.ValueKind == JsonValueKind.True;
        return v.ValueKind is JsonValueKind.True or JsonValueKind.False;
    };

    private static Rule Enum(params string[] allowed) => (JsonElement v, out object value) =>
    {
        value = "";
        if (v.ValueKind != JsonValueKind.String) return false;
        var s = v.GetString();
        if (s is null || !allowed.Contains(s, StringComparer.Ordinal)) return false;
        value = s;
        return true;
    };

    private static Rule Int(int min, int max) => (JsonElement v, out object value) =>
    {
        value = 0;
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var n) || n < min || n > max) return false;
        value = n;
        return true;
    };

    private static Rule EnumList(int maxCount, params string[] allowed) => (JsonElement v, out object value) =>
    {
        value = Array.Empty<string>();
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() is 0 || v.GetArrayLength() > maxCount) return false;
        var list = new List<string>();
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } s || !allowed.Contains(s, StringComparer.Ordinal)) return false;
            list.Add(s);
        }
        value = list;
        return true;
    };

    /// <summary>The metric names of the panel's METRICS table that the pilot has data for (not <c>ping</c>: the pilot sends none).</summary>
    internal static readonly string[] Metrics =
        ["cpu", "gpu", "ram", "swap", "vram", "net", "down", "up", "gputemp", "hotspot", "gpupower", "gpuclock", "cputemp", "cpupower"];

    private static readonly Dictionary<string, Dictionary<string, Rule>> Schemas = new(StringComparer.Ordinal)
    {
        ["clock"] = new() { ["status"] = Bool, ["date"] = Bool, ["align"] = Enum("center") },
        ["analog"] = new() { ["seconds"] = Bool, ["numbers"] = Bool },
        ["stat"] = new() { ["metric"] = Enum(Metrics) },
        ["gauge"] = new() { ["metric"] = Enum(Metrics) },
        ["chart"] = new() { ["metrics"] = EnumList(4, Metrics) },
        ["meters"] = new(),
        ["gpu"] = new() { ["adapter"] = Int(0, 3) },
        ["topprocs"] = new() { ["sort"] = Enum("cpu", "mem") },
        ["processes"] = new(),
        ["sessions"] = new() { ["layout"] = Enum("list") },
        ["label"] = new(),
    };

    /// <summary>Values the pilot fixes whatever the saved config says (no weather data, no process killing).</summary>
    private static readonly Dictionary<string, Dictionary<string, object>> Fixed = new(StringComparer.Ordinal)
    {
        ["clock"] = new() { ["weather"] = false },
        ["processes"] = new() { ["allowKill"] = false },
    };

    /// <summary>The widget types the pilot tablet may show: local system and AI-session widgets and plain labels.</summary>
    internal static IReadOnlyCollection<string> Types => Schemas.Keys;

    public static IReadOnlyDictionary<string, object> Project(string type, IReadOnlyDictionary<string, JsonElement>? saved)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (!Schemas.TryGetValue(type, out var schema)) return result;
        if (saved is not null)
            foreach (var (key, rule) in schema)
                if (saved.TryGetValue(key, out var raw) && rule(raw, out var value)) result[key] = value;
        if (Fixed.TryGetValue(type, out var fixedValues))
            foreach (var (key, value) in fixedValues) result[key] = value;
        return result;
    }
}
