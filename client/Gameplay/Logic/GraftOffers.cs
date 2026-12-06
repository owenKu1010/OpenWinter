using System.Text.Json;

namespace OpenWinter.Client.Gameplay.Logic;

/// <summary>
/// What the graft panel shows, read from the server's "graft-offers" notify (OpenWinter.Game.Players.ForkGraftPanel,
/// docs/NOTIFY.md): the body asked about, the maker's purse and graft pool, the grafts it could make with their costs
/// and why not now, and the grafts the body wears. No Godot here, so the tests read it too.
/// </summary>
public sealed record GraftOffers(uint Bearer, long Gold, int Pool, bool Fast, int Job, bool Removal,
    IReadOnlyList<GraftOffers.Offer> Offers, IReadOnlyList<GraftOffers.Worn> WornGrafts)
{
    /// <summary>One graft the maker could make: <see cref="Code"/> 1 means it can start now, else why not.</summary>
    public sealed record Offer(int Graft, string Label, string Name, string Kind, string Slot, int HitPoints, int Gold, int Xp,
        int FromPool, int Hours, int Code, int MissingSpell, int Spare, bool Suits)
    {
        public bool Ready => Code == GraftOffers.Ok;
    }

    /// <summary>One graft the body wears; <see cref="WitherLeft"/> is the hours until it drops off (0: it stays).</summary>
    public sealed record Worn(int Graft, string Label, string Name, string Slot, int HitPoints, int WitherLeft, string Kind = "");

    public const int Ok = 1;
    public static readonly GraftOffers Empty = new(0, 0, 0, false, -1, false, [], []);

    public static GraftOffers Parse(JsonElement d)
    {
        var offers = new List<Offer>();
        if (d.TryGetProperty("offers", out var os) && os.ValueKind == JsonValueKind.Array)
            foreach (var o in os.EnumerateArray())
                offers.Add(new Offer(I(o, "graft", -1), S(o, "label"), S(o, "name"), S(o, "kind"), S(o, "slot"), I(o, "hp"),
                    I(o, "gold"), I(o, "xp"), I(o, "fromPool"), I(o, "hours"), I(o, "code"), I(o, "missingSpell", -1), I(o, "spare"),
                    !o.TryGetProperty("suits", out var s) || s.ValueKind != JsonValueKind.False));
        var worn = new List<Worn>();
        if (d.TryGetProperty("worn", out var ws) && ws.ValueKind == JsonValueKind.Array)
            foreach (var w in ws.EnumerateArray())
                worn.Add(new Worn(I(w, "graft", -1), S(w, "label"), S(w, "name"), S(w, "slot"), I(w, "hp"), I(w, "witherLeft"), S(w, "kind")));
        // Those it can make now first, then by name; the server's order (the table's) breaks ties.
        var sorted = offers.Select((o, i) => (o, i)).OrderBy(x => x.o.Ready ? 0 : 1).ThenBy(x => x.i).Select(x => x.o).ToList();
        return new GraftOffers(U(d, "bearer"), L(d, "gold"), I(d, "pool"), B(d, "fast"), I(d, "job", -1), B(d, "removal"), sorted, worn);
    }

    /// <summary>
    /// The English text key of a refusal code (the codes of ForkGraft, docs/FORK_API.md "移植体"); {0} in -13 is the spell.
    /// Empty for 1 (done).
    /// </summary>
    public static string Reason(int code) => code switch
    {
        Ok => "",
        0 => "There is no such graft.",
        -1 => "You do not know how to make this kind of graft.",
        -2 => "Your race cannot make this kind of graft.",
        -3 => "This body cannot take this kind of graft.",
        -4 => "That part of the body already bears a graft.",
        -5 => "This body already bears as many of this kind as it can.",
        -6 => "This kind cannot be mixed with the grafts the body already bears.",
        -7 => "Not enough gold.",
        -8 => "Not enough experience.",
        -9 => "You already have a graft under way.",
        -10 => "The body is too far away.",
        -11 => "The body already bears this graft.",
        -12 => "The body does not bear this graft.",
        -13 => "A spell the work needs is not prepared: {0}",
        -14 => "You have already worked on a graft today.",
        -15 => "Not while in combat.",
        -16 => "This is not a fit place for the work.",
        _ => "The graft cannot be made now.",
    };

    /// <summary>The English text key of what a "graft-result" {op} that succeeded did.</summary>
    public static string Done(string op) => op switch
    {
        "begin" => "Work on the graft has begun.",
        "remove" => "Work on taking the graft out has begun.",
        "resume" => "You sit down to the work.",
        "skip" => "You pass the time.",
        "cancel" => "You give up the work.",
        _ => "Done.",
    };

    /// <summary>Where on a body a graft's Slot (free text in fork_graft.2da: HEAD, SKIN, ARMS...) is drawn.</summary>
    public enum Spot { None, Head, Eyes, Face, Neck, Chest, Belly, Back, Arms, Hands, Legs, Feet, Tail, Whole }

    /// <summary>The spot a Slot names, by the words in it; None when it names nothing the chart knows (or is empty).</summary>
    public static Spot SpotOf(string slot)
    {
        string s = slot.Trim().ToUpperInvariant();
        if (s.Length == 0) return Spot.None;
        bool Has(params string[] words) => words.Any(s.Contains);
        if (Has("EYE")) return Spot.Eyes;
        // Before the head: HEART has EAR in it.
        if (Has("HEART", "CHEST", "TORSO", "LUNG", "BREAST", "RIB")) return Spot.Chest;
        if (Has("MOUTH", "FACE", "JAW", "TONGUE", "TEETH", "NOSE")) return Spot.Face;
        if (Has("HEAD", "BRAIN", "MIND", "SKULL", "HORN", "EAR")) return Spot.Head;
        if (Has("NECK", "THROAT", "GILL")) return Spot.Neck;
        if (Has("HAND", "CLAW", "FINGER", "PALM")) return Spot.Hands;
        if (Has("ARM", "TENTACLE", "SHOULDER")) return Spot.Arms;
        if (Has("FOOT", "FEET", "HOOF")) return Spot.Feet;
        if (Has("LEG", "KNEE", "THIGH")) return Spot.Legs;
        if (Has("TAIL")) return Spot.Tail;
        if (Has("BACK", "SPINE", "WING")) return Spot.Back;
        if (Has("BELLY", "STOMACH", "GUT", "ABDOMEN", "WAIST")) return Spot.Belly;
        if (Has("SKIN", "HIDE", "SCALE", "FLESH", "BONE", "BLOOD", "MUSCLE", "BODY", "CARAPACE")) return Spot.Whole;
        return Spot.None;
    }

    /// <summary>The English text key of a place on the body (for its tag); empty for <see cref="Spot.None"/>.</summary>
    public static string SpotKey(Spot spot) => spot switch
    {
        // Keys of their own: "Back" alone is the interface's "go back", "Neck" the necklace slot.
        Spot.Head => "Body part: Head", Spot.Eyes => "Body part: Eyes", Spot.Face => "Body part: Face", Spot.Neck => "Body part: Neck",
        Spot.Chest => "Body part: Chest", Spot.Belly => "Body part: Belly", Spot.Back => "Body part: Back", Spot.Arms => "Body part: Arms",
        Spot.Hands => "Body part: Hands", Spot.Legs => "Body part: Legs", Spot.Feet => "Body part: Feet", Spot.Tail => "Body part: Tail",
        Spot.Whole => "Body part: Whole body", _ => "",
    };

    /// <summary>
    /// The English text key of a kind of graft (a fork_grafttype Label such as ABOLETH): "Aboleth grafts" and so on, as the
    /// books name them (Lords of Madness; Fiend Folio for beholder, fiendish, undead and yuan-ti grafts). Empty when the
    /// label names none of them.
    /// </summary>
    public static string KindKey(string kind)
    {
        string k = kind.Trim().ToUpperInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
        if (k.Length == 0) return "";
        if (k.Contains("ABOLETH")) return "Aboleth grafts";
        if (k.Contains("ILLITHID") || k.Contains("MINDFLAYER")) return "Illithid grafts";
        if (k.Contains("SILTHILAR")) return "Silthilar grafts";
        if (k.Contains("BEHOLDER")) return "Beholder grafts";
        if (k.Contains("FIEND")) return "Fiendish grafts";
        if (k.Contains("UNDEAD")) return "Undead grafts";
        if (k.Contains("YUANTI")) return "Yuan-ti grafts";
        if (k.Contains("CONSTRUCT")) return "Construct grafts";
        if (k.Contains("DRAGON") || k.Contains("DRACONIC")) return "Draconic grafts";
        return "";
    }

    /// <summary>
    /// The text key to look a graft's name up by: the Name cell (or Label) as it is, and when it is written like a 2DA label
    /// (INKSAC, DARKSIGHT_EYES) also as words ("Inksac", "Darksight Eyes"), the way the English book names it.
    /// </summary>
    public static IEnumerable<string> NameKeys(string name)
    {
        string n = name.Trim();
        if (n.Length == 0) yield break;
        yield return n;
        if (n.Any(char.IsLower) || n.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == ' '))) yield break;
        var words = n.Split(['_', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant());
        yield return string.Join(' ', words);
    }

    static string S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int I(JsonElement e, string k, int d = 0) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : d;
    static long L(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : 0;
    static uint U(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetUInt32(out uint n) ? n : 0;
    static bool B(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
