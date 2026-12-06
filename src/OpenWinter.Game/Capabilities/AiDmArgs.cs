using System.Globalization;
using System.Text.Json;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Capabilities;

/// <summary>
/// The arguments of a call that <see cref="AiDmCapabilities.Validate"/> has accepted, so the types are right and the required ones are there.
/// An optional one that was left out reads as its default (0, false, "", empty list, null).
/// </summary>
public sealed class AiDmArgs(World world, JsonElement args)
{
    public World World { get; } = world;
    public JsonElement Raw { get; } = args;

    bool Get(string name, out JsonElement v)
    {
        v = default;
        return Raw.ValueKind == JsonValueKind.Object && Raw.TryGetProperty(name, out v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
    }

    public bool Has(string name) => Get(name, out _);
    public string Str(string name) => Get(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    public int Int(string name) => Get(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
    public double Num(string name) => Get(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    public bool Bool(string name) => Get(name, out var v) && v.ValueKind == JsonValueKind.True;

    public IReadOnlyList<string> Strings(string name) =>
        Get(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : [];

    /// <summary>The object an id argument names, or null when it does not parse or nothing in the world has that id.</summary>
    public GameObject? Object(string name) => TryId(Str(name), out uint id) ? World.Get(id) : null;

    public Creature? Creature(string name) => Object(name) as Creature;

    /// <summary>An object id as the scene lists it: "#1a2b" or "1a2b" (hex).</summary>
    public static bool TryId(string text, out uint id)
    {
        id = 0;
        string t = text.TrimStart('#');
        return t.Length > 0 && uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
    }
}
