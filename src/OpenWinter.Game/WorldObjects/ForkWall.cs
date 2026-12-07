using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// Walls a script makes (接口 241, XPH p.73 astral wall): a placeable turned into a straight
/// piece of wall, <c>length</c> by <c>height</c> by <c>thickness</c> metres, centred on where it stands and lying along
/// its facing. The engine gives it a box of its own in the walkmesh, whatever its model: nobody walks, flies or climbs
/// through it, and it blocks sight. It has its own hit points (a script makes one placeable per 10-foot square, each
/// with its own), can be attacked and broken like any placeable that isn't static, and goes away when its time runs
/// out. A wall may block only one of the two (接口 291, XPH energy wall: opaque, but creatures pass through it). The
/// shape, the time left and what it lets through are its local string <see cref="Local"/>, so a save keeps it. Both
/// rule sets.
/// </summary>
public sealed class ForkWall : IWorldSystem
{
    /// <summary>Placeable local string: "length height thickness seconds-left [open]" (metres; seconds 0 = until destroyed;
    /// open 1 = walked through, 2 = seen through, 3 = both).</summary>
    public const string Local = "OW_WALL";
    /// <summary>Area local int: 1 once a wall was made there (where to look for walls after a load).</summary>
    public const string AreaLocal = "OW_WALL_AREA";
    /// <summary>The thinnest a wall stands in the walkmesh (metres), so no step goes through a wall an inch thick.</summary>
    public const float MinFootprint = 0.5f;
    const float Every = 1f, FindEvery = 5f;

    readonly World _world;
    readonly HashSet<uint> _walls = [];
    float _wait, _find;

    /// <summary>677 C: how a wall ended.</summary>
    public enum End { Destroyed, Broken, Expired }

    /// <summary>677 C: a wall left the world: the wall, why, and the spells.2da row that did it (-1 none).
    /// Broken is one of its breakers (<see cref="BreakBy"/>: dispelled, disintegrated); Destroyed is anything else, a spell's damage included.</summary>
    public event Action<Placeable, End, int>? Ended;

    End _why;
    int _spell = -1;

    public ForkWall(World world)
    {
        _world = world;
        world.ObjectRemoved += o =>
        {
            if (o is not Placeable p || !p.Locals.Strings.ContainsKey(Local)) return;
            var why = _why;
            int spell = why == End.Destroyed ? Rules.HitPoints.KillingSpell(p) : _spell;
            _why = End.Destroyed;
            _spell = -1;
            _walls.Remove(p.Id);
            Ended?.Invoke(p, why, spell);
        };
    }

    public readonly record struct Shape(float Length, float Height, float Thickness, float Left, int Open = 0)
    {
        public bool BlocksMovement => (Open & Passable) == 0;
        public bool BlocksSight => (Open & Transparent) == 0;
        /// <summary>Drawn as nothing (接口 417 item 7, wall of force): it stops what it stops and the client shows no box.</summary>
        public bool Invisible => (Open & Unseen) != 0;
    }

    /// <summary>The bits of <see cref="Shape.Open"/>.</summary>
    public const int Passable = 1, Transparent = 2, Unseen = 4;

    /// <summary>Placeable local strings (接口 417 item 7): spell ids (comma separated) that destroy the wall outright, and
    /// "damage-type-bits percent" pairs (';' between) that scale the damage of those types it takes.</summary>
    public const string BreakLocal = "OW_WALL_BREAK", WeakLocal = "OW_WALL_WEAK";

    public static Shape? Of(Placeable p)
    {
        if (!p.Locals.Strings.TryGetValue(Local, out var text)) return null;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;
        float F(int i) => i < parts.Length && float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
        var s = new Shape(F(0), F(1), F(2), F(3), (int)F(4));
        return s.Length > 0 && s.Height > 0 ? s : null;
    }

    static void Save(Placeable p, Shape s) =>
        p.Locals.Strings[Local] = string.Join(' ', (s.Open == 0 ? new[] { s.Length, s.Height, s.Thickness, s.Left } : new[] { s.Length, s.Height, s.Thickness, s.Left, s.Open })
            .Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Turns <paramref name="p"/> into a wall: the sizes in metres, <paramref name="hp"/> its hit points (0 keeps its own),
    /// <paramref name="seconds"/> how long it stands (0 until broken or destroyed). False for bad sizes.
    /// </summary>
    public bool Make(Placeable p, float length, float height, float thickness, int hp, float seconds)
    {
        if (length <= 0 || height <= 0 || thickness < 0 || length > 100 || height > 100 || thickness > 20 || seconds < 0) return false;
        Save(p, new Shape(length, height, thickness, seconds));
        p.Static = false;
        if (hp > 0) p.HitPoints = p.CurrentHitPoints = hp;
        if (p.Area != null) p.Area.Locals.Ints[AreaLocal] = 1;
        _walls.Add(p.Id);
        _world.MarkChanged(p);
        WalkmeshBuilder.Refresh(_world, p);
        return true;
    }

    /// <summary>Which of walking and sight a wall stops (接口 291). False when the placeable isn't a wall.</summary>
    public bool Blocking(Placeable p, bool movement, bool sight)
    {
        if (Of(p) is not { } s) return false;
        Save(p, s with { Open = (s.Open & Unseen) | (movement ? 0 : Passable) | (sight ? 0 : Transparent) });
        _world.MarkChanged(p);
        WalkmeshBuilder.Refresh(_world, p);
        return true;
    }

    /// <summary>
    /// Puts a wall placeable's box in the walkmesh (owned by the placeable): the ground it stands on, and its four sides
    /// as obscuring faces up to its height. False when the placeable isn't a wall.
    /// </summary>
    public static bool AddFootprint(Walkmesh wm, Placeable p)
    {
        if (Of(p) is not { } s) return false;
        float yaw = p.FacingDegrees * MathF.PI / 180, half = s.Length / 2, depth = MathF.Max(s.Thickness, MinFootprint) / 2;
        var along = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0);
        var across = new Vector3(-along.Y, along.X, 0);
        var o = p.Position;
        Vector3 C(float a, float b, float z) => o + along * a + across * b + new Vector3(0, 0, z);
        var corners = new[] { (-half, -depth), (half, -depth), (half, depth), (-half, depth) };
        const int Obscuring = 2;
        int owner = (int)p.Id;
        // the ground under it: a flat face nobody may stand on
        wm.Add(C(-half, -depth, 0.02f), C(half, -depth, 0.02f), C(half, depth, 0.02f), Obscuring, false, owner);
        wm.Add(C(-half, -depth, 0.02f), C(half, depth, 0.02f), C(-half, depth, 0.02f), Obscuring, false, owner);
        for (int i = 0; i < 4; i++)
        {
            var (a0, b0) = corners[i];
            var (a1, b1) = corners[(i + 1) % 4];
            wm.Add(C(a0, b0, 0), C(a1, b1, 0), C(a1, b1, s.Height), Obscuring, false, owner);
            wm.Add(C(a0, b0, 0), C(a1, b1, s.Height), C(a0, b0, s.Height), Obscuring, false, owner);
        }
        wm.SetOwnerEnabled(owner, s.BlocksMovement);    // one walked through stays out of every ground query
        return true;
    }

    /// <summary>Draws the wall as nothing, or as the box again (接口 417 item 7). False when the placeable isn't a wall.</summary>
    public bool Invisible(Placeable p, bool invisible)
    {
        if (Of(p) is not { } s) return false;
        Save(p, s with { Open = invisible ? s.Open | Unseen : s.Open & ~Unseen });
        _world.MarkChanged(p);
        return true;
    }

    /// <summary>The spell ids that break the wall.</summary>
    public static IEnumerable<int> Breakers(Placeable p) =>
        (p.Locals.Strings.GetValueOrDefault(BreakLocal) ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(t => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? id : -1).Where(id => id >= 0);

    /// <summary>Sets what breaks the wall: spell ids, comma separated ("" for none). False when it isn't a wall or the text can't be read.</summary>
    public bool SetBreakers(Placeable p, string spells)
    {
        if (Of(p) == null) return false;
        spells = spells.Trim();
        if (spells.Length > 0 && !spells.Split(',', StringSplitOptions.TrimEntries).All(t => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out _))) return false;
        if (spells.Length == 0) p.Locals.Strings.Remove(BreakLocal); else p.Locals.Strings[BreakLocal] = spells;
        return true;
    }

    /// <summary>A spell that is one of the wall's breakers takes it down at once (dispel, disintegrate, a stone shaped): true when it did.</summary>
    public bool BreakBy(Placeable p, int spellId)
    {
        if (spellId < 0 || p.IsDestroyed || Of(p) == null || !Breakers(p).Contains(spellId)) return false;
        _walls.Remove(p.Id);
        _why = End.Broken;
        _spell = spellId;
        _world.Destroy(p);
        return true;
    }

    /// <summary>Sets how much more or less of one kind of damage the wall takes (fire on a wall of ice: 200). Percent 100 takes the row away. False when it isn't a wall.</summary>
    public bool SetWeakness(Placeable p, int damageTypes, int percent)
    {
        if (Of(p) == null || damageTypes <= 0 || percent < 0 || percent > 10000) return false;
        var rows = Weaknesses(p).Where(r => r.Types != damageTypes).ToList();
        if (percent != 100) rows.Add((damageTypes, percent));
        if (rows.Count == 0) p.Locals.Strings.Remove(WeakLocal);
        else p.Locals.Strings[WeakLocal] = string.Join(';', rows.Select(r => r.Types.ToString(CultureInfo.InvariantCulture) + " " + r.Percent.ToString(CultureInfo.InvariantCulture)));
        return true;
    }

    static IEnumerable<(int Types, int Percent)> Weaknesses(Placeable p)
    {
        foreach (var row in (p.Locals.Strings.GetValueOrDefault(WeakLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = row.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 2 && int.TryParse(t[0], NumberStyles.None, CultureInfo.InvariantCulture, out int types) && int.TryParse(t[1], NumberStyles.None, CultureInfo.InvariantCulture, out int pct))
                yield return (types, pct);
        }
    }

    /// <summary>
    /// The damage a wall takes (called where damage meets a placeable): a breaking spell makes it more than it can stand, the
    /// weaknesses scale their types; anything else is as given. A placeable without these locals is untouched.
    /// </summary>
    public static IReadOnlyDictionary<int, int> Taken(Placeable p, int spellId, IReadOnlyDictionary<int, int> byType)
    {
        if (p.Locals.Strings.Count == 0 || Of(p) == null) return byType;
        if (spellId >= 0 && Breakers(p).Contains(spellId))
            return new Dictionary<int, int> { [Combat.CombatK.DamageMagical] = Math.Max(1, p.CurrentHitPoints) + 1000 };
        var rows = Weaknesses(p).ToList();
        if (rows.Count == 0) return byType;
        var changed = new Dictionary<int, int>(byType);
        foreach (var type in changed.Keys.ToList())
            foreach (var (types, pct) in rows)
                if ((types & type) != 0) { changed[type] = changed[type] * pct / 100; break; }
        return changed;
    }

    /// <summary>Whether a walkmesh owner is a standing wall that stops sight.</summary>
    public static bool BlocksSight(World w, uint owner) => w.Get(owner) is Placeable { IsDestroyed: false } p && Of(p) is { BlocksSight: true };

    public void Step(float dt)
    {
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            foreach (var area in _world.Areas)
                if (area.Locals.Ints.GetValueOrDefault(AreaLocal) == 1)
                    foreach (var o in area.Objects)
                        if (o is Placeable p && p.Locals.Strings.ContainsKey(Local)) _walls.Add(p.Id);
        }
        if (_walls.Count == 0) { _wait = 0; return; }
        _wait += dt;
        if (_wait < Every) return;
        float elapsed = _wait;
        _wait = 0;
        foreach (uint id in _walls.ToList())
        {
            if (_world.Get(id) is not Placeable { IsDestroyed: false } p || Of(p) is not { } s) { _walls.Remove(id); continue; }
            if (s.Left <= 0) continue;
            float left = s.Left - elapsed;
            if (left <= 0)
            {
                _walls.Remove(id);
                _why = End.Expired;
                _world.Destroy(p);
                continue;
            }
            Save(p, s with { Left = left });
        }
    }

    /// <summary>WallBlocks (push the wall, stops movement 0/1, stops sight 0/1; pops 1, 0 not a wall yet, -1 not a placeable).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WallBlocks")]
    static void BlocksCall(Nwnx.NwnxCall n)
    {
        bool sight = n.PopInt() != 0, movement = n.PopInt() != 0;
        var p = n.PopObject<Placeable>();
        n.Push(p == null ? -1 : n.World.System<ForkWall>().Blocking(p, movement, sight) ? 1 : 0);
    }

    /// <summary>WallHidden (push the wall, 0/1 drawn as nothing; pops 1, 0 not a wall yet, -1 not a placeable).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WallHidden")]
    static void HiddenCall(Nwnx.NwnxCall n)
    {
        bool hidden = n.PopInt() != 0;
        var p = n.PopObject<Placeable>();
        n.Push(p == null ? -1 : n.World.System<ForkWall>().Invisible(p, hidden) ? 1 : 0);
    }

    /// <summary>WallBreakers (push the wall, the spell ids "12,34"; pops 1, 0 not a wall or the text can't be read, -1 not a placeable).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WallBreakers")]
    static void BreakersCall(Nwnx.NwnxCall n)
    {
        string text = n.PopString();
        var p = n.PopObject<Placeable>();
        n.Push(p == null ? -1 : n.World.System<ForkWall>().SetBreakers(p, text) ? 1 : 0);
    }

    /// <summary>WallBreakBy (push the wall, the spell id; pops 1 it came down, 0 the spell is not one of its breakers, -1 not a wall).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WallBreakBy")]
    static void BreakByCall(Nwnx.NwnxCall n)
    {
        int spell = n.PopInt();
        var p = n.PopObject<Placeable>();
        n.Push(p == null || Of(p) == null ? -1 : n.World.System<ForkWall>().BreakBy(p, spell) ? 1 : 0);
    }

    /// <summary>WallWeakness (push the wall, the DAMAGE_TYPE_* bits, the percent of that damage it takes; pops 1, 0 not a wall or bad numbers, -1 not a placeable).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WallWeakness")]
    static void WeaknessCall(Nwnx.NwnxCall n)
    {
        int percent = n.PopInt(), types = n.PopInt();
        var p = n.PopObject<Placeable>();
        n.Push(p == null ? -1 : n.World.System<ForkWall>().SetWeakness(p, types, percent) ? 1 : 0);
    }

    /// <summary>MakeWall (push the placeable, length, height, thickness (metres), hit points, seconds; pops 1, 0 bad sizes, -1 not a placeable).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "MakeWall")]
    static void MakeCall(Nwnx.NwnxCall n)
    {
        float seconds = n.PopFloat(); int hp = n.PopInt(); float thickness = n.PopFloat(); float height = n.PopFloat(); float length = n.PopFloat();
        var p = n.PopObject<Placeable>();
        n.Push(p == null ? -1 : n.World.System<ForkWall>().Make(p, length, height, thickness, hp, seconds) ? 1 : 0);
    }
}
