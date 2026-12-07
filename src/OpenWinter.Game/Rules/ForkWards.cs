using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A circle round an object that some creatures can't enter of their own will: Book of Exalted Deeds' celestial mystic's
/// 10th-level aura (undead of fewer than 10 HD; p.56), PHB 3.5's magic circle against evil keeping out nongood summoned
/// creatures (p.249), and the like.
/// <para>
/// A script registers it on an object by tag: radius (feet) and whom it bars — a race (-1 any), fewer than MaxHD hit dice
/// (0 any), an alignment (0 any, 1 evil, 2 not good, 3 good, 4 not evil), summoned creatures only. The owner and its
/// own associates are never barred. Kept in the owner's locals, so it is saved with it; it moves with the owner.
/// </para>
/// <list type="bullet">
/// <item>PnP rules: a barred creature's step that would take it from outside the circle to inside doesn't happen; a
/// scripted move stops and fails as blocked by the owner (OnBlocked), so its AI can go another way.</item>
/// <item>Both rules: once a second, a barred creature newly inside (the owner walked onto it, it was brought or summoned
/// there; under the classic rules also walked in) gets the NWNX event <see cref="Event"/> — TAG, OWNER — and the ward's
/// script runs with the creature as OBJECT_SELF and its locals OW_WARD_TAG (string) and OW_WARD_OWNER (object) set
/// (to dispel a summoned one, say).</item>
/// </list>
/// </summary>
public static class ForkWards
{
    public const string LocalTags = "OW_WARD_TAGS", LocalPrefix = "OW_WARD_", TagLocal = "OW_WARD_TAG", OwnerLocal = "OW_WARD_OWNER";
    /// <summary>NWNX event on the barred creature found inside: TAG, OWNER. Not skippable.</summary>
    public const string Event = "OW_ON_WARD_INSIDE";
    public const int AnyAlign = 0, Evil = 1, NotGood = 2, Good = 3, NotEvil = 4, Chaotic = 5, Lawful = 6, NotChaotic = 7, NotLawful = 8;
    /// <summary>接口 524: the pseudo type of <see cref="Ward.Types"/> for everything alive (all the types but construct, elemental, outsider and undead).</summary>
    public const string Living = "Living";
    const float Foot = 0.3048f;

    public sealed class Ward
    {
        public string Tag = "", Script = "";
        public float Feet = 10;
        public int Race = -1, MaxHD, Align = AnyAlign;
        public bool SummonedOnly;
        /// <summary>接口 524 (PHB antilife shell): creature types barred, ";" apart (<see cref="CreatureRules.TypeNames"/>, or <see cref="Living"/>: all but constructs, elementals, outsiders and undead); empty: any.</summary>
        public string Types = "";

        public string Text() => string.Join('|', Feet.ToString("R", CultureInfo.InvariantCulture),
            Race.ToString(CultureInfo.InvariantCulture), MaxHD.ToString(CultureInfo.InvariantCulture),
            Align.ToString(CultureInfo.InvariantCulture), SummonedOnly ? "1" : "0", Script, Types);

        public static Ward? Parse(string tag, string? text)
        {
            var p = (text ?? "").Split('|');
            if (p.Length < 6) return null;
            int I(int i) => int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            return new Ward
            {
                Tag = tag, Feet = float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 10,
                Race = I(1), MaxHD = I(2), Align = I(3), SummonedOnly = I(4) != 0, Script = p[5], Types = p.Length > 6 ? p[6] : "",
            };
        }

        /// <summary>Whether the ward keeps this creature out.</summary>
        public bool Bars(World w, GameObject owner, Creature c)
        {
            if (c == owner || c.IsDead || c.Master == owner.Id) return false;
            if (Race >= 0 && c.Race != Race) return false;
            if (MaxHD > 0 && c.TotalLevel >= MaxHD) return false;
            if (SummonedOnly && !Combat.CombatSystem.Conjured(c)) return false;
            if (Types.Length > 0 && !OfType(w, c)) return false;
            return Align switch
            {
                Evil => c.GoodEvil <= 30,
                NotGood => c.GoodEvil < 70,
                Good => c.GoodEvil >= 70,
                NotEvil => c.GoodEvil > 30,
                Chaotic => c.LawfulChaotic <= 30,
                NotLawful => c.LawfulChaotic < 70,
                Lawful => c.LawfulChaotic >= 70,
                NotChaotic => c.LawfulChaotic > 30,
                _ => true,
            };
        }

        bool OfType(World w, Creature c)
        {
            string type = CreatureRules.CreatureType(w, c);
            foreach (string name in Types.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(name, Living, StringComparison.OrdinalIgnoreCase) ? type is not ("Construct" or "Elemental" or "Outsider" or "Undead")
                    : string.Equals(name, type, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool Holds(GameObject owner, Vector3 p) => owner.Area != null && Vector2.Distance(new(owner.Position.X, owner.Position.Y), new(p.X, p.Y)) <= Feet * Foot;
    }

    static string Clean(string tag) => tag.Replace("|", "");

    public static List<string> Tags(GameObject o) =>
        (o.Locals.Strings.GetValueOrDefault(LocalTags) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    sealed class State
    {
        public readonly List<GameObject> Owners = new();
        public readonly Dictionary<(uint Owner, string Tag), HashSet<uint>> Inside = new();
        public readonly Dictionary<uint, Vector3> At = new();   // request 766: where each owner was at the last look
        public bool Scanned;
    }

    static readonly ConditionalWeakTable<World, State> States = new();
    static State Of(World w) => States.GetValue(w, _ => new State());

    /// <summary>Gives the object the ward, in place of one of the same tag. False with an empty tag or no radius.</summary>
    public static bool Add(World w, GameObject owner, Ward ward)
    {
        ward.Tag = Clean(ward.Tag);
        if (ward.Tag.Length == 0 || ward.Feet <= 0) return false;
        var tags = Tags(owner);
        if (!tags.Contains(ward.Tag)) tags.Add(ward.Tag);
        owner.Locals.Strings[LocalTags] = string.Join('|', tags);
        owner.Locals.Strings[LocalPrefix + ward.Tag] = ward.Text();
        var s = Of(w);
        if (!s.Owners.Contains(owner)) s.Owners.Add(owner);
        s.At[owner.Id] = owner.Position;
        // Who stands inside already isn't "newly inside".
        if (owner.Area != null)
            s.Inside[(owner.Id, ward.Tag)] = owner.Area.Objects.OfType<Creature>().Where(c => ward.Holds(owner, c.Position)).Select(c => c.Id).ToHashSet();
        return true;
    }

    /// <summary>Takes the ward of the tag away, or every one with "". True when one went.</summary>
    public static bool Remove(World w, GameObject owner, string tag)
    {
        var tags = Tags(owner);
        var gone = tag.Length == 0 ? tags.ToList() : tags.Where(t => t == Clean(tag)).ToList();
        foreach (string t in gone) { owner.Locals.Strings.Remove(LocalPrefix + t); tags.Remove(t); Of(w).Inside.Remove((owner.Id, t)); }
        if (tags.Count == 0) { owner.Locals.Strings.Remove(LocalTags); Of(w).Owners.Remove(owner); }
        else owner.Locals.Strings[LocalTags] = string.Join('|', tags);
        return gone.Count > 0;
    }

    /// <summary>接口 524: the creature types the ward of that tag bars (";" apart, or <see cref="Living"/>; empty: any). False when the owner has no such ward.</summary>
    public static bool SetTypes(GameObject owner, string tag, string types)
    {
        if (Get(owner, tag) is not { } ward) return false;
        ward.Types = types.Replace("|", "");
        owner.Locals.Strings[LocalPrefix + ward.Tag] = ward.Text();
        return true;
    }

    public static Ward? Get(GameObject owner, string tag) => Ward.Parse(Clean(tag), owner.Locals.Strings.GetValueOrDefault(LocalPrefix + Clean(tag)));

    static List<GameObject> Owners(World w)
    {
        var s = Of(w);
        if (!s.Scanned)
        {
            // A loaded game: the wards are in the owners' locals.
            s.Scanned = true;
            foreach (var o in w.AllObjects)
                if (o.Locals.Strings.ContainsKey(LocalTags) && !s.Owners.Contains(o)) s.Owners.Add(o);
        }
        s.Owners.RemoveAll(o => o.IsDestroyed || !o.Locals.Strings.ContainsKey(LocalTags));
        return s.Owners;
    }

    /// <summary>The owner of a ward that keeps the creature from stepping from where it is to <paramref name="to"/>, or null (PnP only).</summary>
    public static GameObject? Barring(World w, Creature c, Vector3 to)
    {
        if (c.Area == null || !Combat.ForkClassRules.Pnp(w)) return null;
        if (Combat.ForkRangedWind.BarsMove(c, to) is { } gust) return gust;   // request 766: a wind wall
        var owners = Owners(w);
        if (owners.Count == 0) return null;
        foreach (var owner in owners)
        {
            if (owner.Area != c.Area || owner is Creature { IsDead: true }) continue;
            foreach (string tag in Tags(owner))
                if (Get(owner, tag) is { } ward && ward.Holds(owner, to) && !ward.Holds(owner, c.Position) && ward.Bars(w, owner, c))
                    return owner;
        }
        return null;
    }

    /// <summary>The circles (centre, metres) of the wards that bar the creature, for its path to go round (request 122; PnP only). A circle that holds the creature is left out.</summary>
    public static List<(Vector2 Centre, float Radius)>? Circles(World w, Creature c)
    {
        if (c.Area == null || !Combat.ForkClassRules.Pnp(w)) return null;
        var owners = Owners(w);
        if (owners.Count == 0) return null;
        List<(Vector2, float)>? list = null;
        foreach (var owner in owners)
        {
            if (owner.Area != c.Area || owner is Creature { IsDead: true }) continue;
            foreach (string tag in Tags(owner))
                if (Get(owner, tag) is { } ward && !ward.Holds(owner, c.Position) && ward.Bars(w, owner, c))
                    (list ??= new()).Add((new Vector2(owner.Position.X, owner.Position.Y), ward.Feet * Foot));
        }
        return list;
    }

    /// <summary>Whether a ward keeps <paramref name="attacker"/> from touching <paramref name="defender"/> (request 432): the defender stands in a circle that bars the attacker, wherever the attacker is. PnP only.</summary>
    public static bool BlocksContact(World w, Creature attacker, Creature defender)
    {
        if (defender.Area == null || attacker.Area != defender.Area || !Combat.ForkClassRules.Pnp(w)) return false;
        foreach (var owner in Owners(w))
        {
            if (owner.Area != defender.Area || owner is Creature { IsDead: true }) continue;
            foreach (string tag in Tags(owner))
                if (Get(owner, tag) is { SummonedOnly: true } ward && ward.Holds(owner, defender.Position) && ward.Bars(w, owner, attacker)) return true;
        }
        return false;
    }

    /// <summary>Once a second: barred creatures newly inside a ward get its event and script.</summary>
    public static void Poll(World w)
    {
        var owners = Owners(w);
        if (owners.Count == 0) return;
        var s = Of(w);
        foreach (var owner in owners.ToList())
        {
            if (owner.Area == null || owner is Creature { IsDead: true }) continue;
            var was = s.At.GetValueOrDefault(owner.Id, owner.Position);
            s.At[owner.Id] = owner.Position;
            foreach (string tag in Tags(owner))
            {
                if (Get(owner, tag) is not { } ward) continue;
                var now = owner.Area.Objects.OfType<Creature>().Where(c => ward.Holds(owner, c.Position)).ToList();
                var before = s.Inside.GetValueOrDefault((owner.Id, tag));
                s.Inside[(owner.Id, tag)] = now.Select(c => c.Id).ToHashSet();
                if (before == null) continue;
                foreach (var c in now)
                    if (!before.Contains(c.Id) && ward.Bars(w, owner, c))
                        // Request 766: the owner brought the ward over it (it would still be outside where the owner stood).
                        Inside(w, owner, ward, c, was != owner.Position && Vector2.Distance(new(was.X, was.Y), new(c.Position.X, c.Position.Y)) > ward.Feet * Foot);
            }
        }
    }

    /// <summary>A barred creature was found newly inside a ward (the owner, the creature, the ward's tag).</summary>
    public static event Action<World, GameObject, Creature, string>? Entered;

    /// <summary>Request 766: int on the barred creature while the ward's script runs (and event data OWNER_MOVED): 1 the owner's own movement made the overlap.</summary>
    public const string MovedLocal = "OW_WARD_OWNER_MOVED";

    static void Inside(World w, GameObject owner, Ward ward, Creature c, bool moved)
    {
        Entered?.Invoke(w, owner, c, ward.Tag);
        NwnxEvent.Begin(w, Event, c)?.Add("TAG", ward.Tag).Add("OWNER", owner).Add("OWNER_MOVED", moved ? 1 : 0).Fire();
        if (ward.Script.Length == 0) return;
        c.Locals.Strings[TagLocal] = ward.Tag;
        c.Locals.Objects[OwnerLocal] = owner.Id;
        c.Locals.Ints[MovedLocal] = moved ? 1 : 0;
        try { w.Scripts.Run(ward.Script, c.Id); }
        finally { c.Locals.Strings.Remove(TagLocal); c.Locals.Objects.Remove(OwnerLocal); c.Locals.Ints.Remove(MovedLocal); }
    }
}
