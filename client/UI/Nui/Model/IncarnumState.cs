using System.Text.Json;

namespace OpenWinter.Client.UI.Nui.Model;

/// <summary>
/// The engine's "incarnum-state" notify (OpenWinter.Game.Players.ForkIncarnumPanel, 專案資料/暫存/A12-魂能窗協定.md) read
/// into plain records, for the soulmeld window. Godot-free so the tests can read a sample. Every field is optional: an older
/// server (no acts) or a newer one (more fields) still reads.
/// </summary>
public sealed record IncarnumState(
    bool Enabled, bool CanShape, int Pool, int Free, int Damage, int Invested, int TotalMelds, bool DeadMagic, int RapidLeft, int RebindLeft, bool Detect,
    IReadOnlyList<IncarnumState.ClassInfo> Classes, IReadOnlyList<IncarnumState.Shaped> Melds, IReadOnlyList<IncarnumState.Available> Choices,
    IReadOnlyList<IncarnumState.Ability> Activated, IReadOnlyList<IncarnumState.Act> Acts, IReadOnlyList<IncarnumState.Receptacle> Others)
{
    /// <summary>A12: how many soulmelds Expanded Soulmeld Capacity can go on (0: no checkbox).</summary>
    public int ExpandedCount { get; init; }
    /// <summary>A12: Share Soulmeld — null without the feat, else whether the soulmelds are shared with the companion.</summary>
    public bool? Share { get; init; }
    /// <summary>A12: Shape Soulmeld feats still waiting for their soulmeld, each with the soulmelds it may take.</summary>
    public IReadOnlyList<ShapeChoice> Choose { get; init; } = [];

    public sealed record ShapeChoice(int Feat, string Name, IReadOnlyList<Pick> Melds);
    public sealed record Pick(int Meld, string Label, string Name);

    public sealed record ClassInfo(int Cls, int Level, int Meldshaper, int MaxMelds, int Links, string[] Chakras, int Capacity, int TotemCapacity);
    public sealed record Shaped(int Meld, string Label, string Name, int Cls, string[] Chakra, string[] Links, int Essentia, int Capacity, int Dc, bool Save)
    {
        /// <summary>A12: Expanded Soulmeld Capacity is on it.</summary>
        public bool Expanded { get; init; }
    }
    public sealed record Available(int Meld, string Label, string Name, int Cls, string[] Chakras, string[] Align, bool Fits, bool Totem);
    public sealed record Ability(string Kind, int Left, int Uses, bool Active);
    public sealed record Act(string Label, string Name, int Meld, string Shape, bool Aimed, bool Cooling);
    public sealed record Receptacle(string Name, string Label, int Essentia, int Capacity);

    /// <summary>The chakras from the crown down, as the body chart places them (the order of the engine's Chakra flags).</summary>
    public static readonly string[] BodyOrder = ["Crown", "Brow", "Throat", "Shoulder", "Arm", "Heart", "Palm", "Waist", "Feet", "Soul", "Totem"];

    /// <summary>A 6th-level incarnate with two melds shaped, one bound, a feat receptacle and an act (the tests' and the verify run's sample).</summary>
    public const string Sample = """
    {"enabled":true,"canShape":true,"pool":7,"free":2,"damage":1,"invested":5,"totalMelds":3,"deadMagic":false,"rapidLeft":0,"rebindLeft":0,"detect":true,
     "classes":[{"cls":76,"level":6,"meldshaper":6,"maxMelds":3,"links":1,"chakras":["Crown","Feet","Palm"],"capacity":2,"totemCapacity":3}],
     "shaped":[{"meld":3,"label":"lamia_belt","name":"Lamia Belt","cls":76,"chakra":["Waist"],"links":[],"essentia":2,"capacity":2,"dc":14,"save":false},
               {"meld":7,"label":"planar_ward","name":"Planar Ward","cls":76,"chakra":["Crown"],"links":["Crown"],"essentia":1,"capacity":2,"dc":14,"save":true}],
     "available":[{"meld":3,"label":"lamia_belt","name":"Lamia Belt","cls":76,"chakras":["Waist"],"align":[],"fits":true,"totem":false},
                  {"meld":7,"label":"planar_ward","name":"Planar Ward","cls":76,"chakras":["Crown","Heart"],"align":[],"fits":true,"totem":false},
                  {"meld":9,"label":"sailing_robe","name":"Sailing Robe","cls":76,"chakras":["Waist"],"align":[],"fits":true,"totem":false},
                  {"meld":11,"label":"unicorn_horn","name":"Unicorn Horn","cls":76,"chakras":["Brow"],"align":["Good"],"fits":false,"totem":false},
                  {"meld":12,"label":"crystal_helm","name":"Crystal Helm","cls":76,"chakras":["Crown","Brow"],"align":[],"fits":true,"totem":false}],
     "activated":[{"kind":"Radiance","left":1,"uses":1,"active":false},{"kind":"Smite","left":2,"uses":2,"active":false}],
     "acts":[{"label":"planar_ward_bolt","name":"Planar Ward","meld":7,"shape":"Ray","aimed":true,"cooling":false}],
     "others":[{"name":"F28207","label":"Midnight Augmentation","essentia":2,"capacity":4}]}
    """;

    public static readonly IncarnumState Off =new(false, false, 0, 0, 0, 0, 0, false, 0, 0, false, [],[], [], [], [], []);

    public static IncarnumState Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Parse(doc.RootElement);
    }

    public static IncarnumState Parse(JsonElement s)
    {
        if (s.ValueKind != JsonValueKind.Object || !Bool(s, "enabled")) return Off;
        var picks = new Dictionary<int, List<Pick>>();
        foreach (var x in Many(s, "allMelds", x => x))
            picks[Int(x, "feat")] = Many(x, "melds", y => new Pick(Int(y, "meld"), Str(y, "label"), Str(y, "name")));
        return new IncarnumState(
            true, Bool(s, "canShape"), Int(s, "pool"), Int(s, "free"), Int(s, "damage"), Int(s, "invested"), Int(s, "totalMelds"),
            Bool(s, "deadMagic"), Int(s, "rapidLeft"), Int(s, "rebindLeft"), Bool(s, "detect"),
            Many(s, "classes", c => new ClassInfo(Int(c, "cls"), Int(c, "level"), Int(c, "meldshaper"), Int(c, "maxMelds"), Int(c, "links"),
                Strings(c, "chakras"), Int(c, "capacity"), Int(c, "totemCapacity"))),
            Many(s, "shaped", m => new Shaped(Int(m, "meld"), Str(m, "label"), Str(m, "name"), Int(m, "cls"), Strings(m, "chakra"), Strings(m, "links"),
                Int(m, "essentia"), Int(m, "capacity"), Int(m, "dc"), Bool(m, "save")) { Expanded = Bool(m, "expanded") }),
            Many(s, "available", a => new Available(Int(a, "meld"), Str(a, "label"), Str(a, "name"), Int(a, "cls"), Strings(a, "chakras"),
                Strings(a, "align"), Bool(a, "fits"), Bool(a, "totem"))),
            Many(s, "activated", x => new Ability(Str(x, "kind"), Int(x, "left"), Int(x, "uses"), Bool(x, "active"))),
            Many(s, "acts", x => new Act(Str(x, "label"), Str(x, "name"), Int(x, "meld"), Str(x, "shape"), Bool(x, "aimed"), Bool(x, "cooling"))),
            Many(s, "others", o => new Receptacle(Str(o, "name"), Str(o, "label"), Int(o, "essentia"), Int(o, "capacity"))))
        {
            ExpandedCount = Int(s, "expandedCount"),
            Share = s.TryGetProperty("share", out var sh) && sh.ValueKind is JsonValueKind.True or JsonValueKind.False ? sh.GetBoolean() : null,
            Choose = Many(s, "choose", x => new ShapeChoice(Int(x, "feat"), Str(x, "name"), picks.GetValueOrDefault(Int(x, "feat")) ?? [])),
        };
    }

    /// <summary>
    /// Why a soulmeld of the list can't be added to the draft now (an English key for UiLanguage.T), or "" when it can.
    /// <paramref name="taken"/>: the chakras the draft already holds; <paramref name="count"/>: how many melds the draft has.
    /// </summary>
    public string WhyNot(Available a, ISet<string> taken, int count)
    {
        if (DeadMagic) return "No soulmeld works in a dead magic zone.";
        if (!CanShape) return "You have shaped today: rest first.";
        if (count >= TotalMelds) return "No room for more soulmelds.";
        if (!a.Fits) return a.Align.Length > 0 ? "Your alignment or level does not suit it yet." : "Your level does not reach it yet.";
        if (a.Chakras.Length > 0 && a.Chakras.All(taken.Contains)) return "Every chakra it can take already holds a soulmeld.";
        return "";
    }

    /// <summary>The free essentia of a draft: the pool less what the draft's melds and the feats hold.</summary>
    public static int FreeOf(int pool, IEnumerable<int> invested) => pool - invested.Sum();

    static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    static int Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetInt32(out int i) ? i : 0;
    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static string[] Strings(JsonElement e, string n) =>
        !e.TryGetProperty(n, out var v) ? []
        : v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray()
        : v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Split(new[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
    static List<T> Many<T>(JsonElement e, string n, Func<JsonElement, T> read) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(read).ToList() : [];
}
