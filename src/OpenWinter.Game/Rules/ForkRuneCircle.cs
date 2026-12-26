using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Rune circles (request 534; Craft Rune Circle, Races of Stone p.168): a magic circle cut into the ground that gives the creatures standing in it its
/// effect for as long as they stand there. A circle is a placeable tagged <see cref="Tag"/> (saved with its area, seen and attacked like any placeable:
/// it has hit points, and when it is destroyed its effect goes) whose ints say which circle it is (<see cref="LabelLocal"/>, <see cref="RadiusLocal"/>,
/// <see cref="MakerLocal"/>). fork_runecircle.2da (K2 fills it): Label; Name; Radius (feet, 5/10/15/20/40…); Races (racialtypes rows or labels, ';': who gets
/// the effect, empty for everyone); Maker (the same, who may cut it, empty for anyone); HP (hit points of the stone, default 60); Appearance (placeables.2da
/// row, default 157, the look of nothing); and the effects: Attack (morale bonus to attack rolls), ACDeflect (deflection bonus to AC; the original's
/// "against evil" is not told apart yet), SaveAll (resistance bonus to all saves), SkillMod ("Perform:5;…"), Immune (IMMUNITY_TYPE names, ';').
/// The effects are tagged <see cref="EffectTagPrefix"/><c>LABEL</c>, laid once a second on whoever is inside and taken off whoever is not. Circles that
/// change how spells are cast (a spell as if empowered, an extra summon) and the abilities they give are not made yet.
/// </summary>
public sealed class ForkRuneCircle : IWorldSystem
{
    public const string Tag = "OW_RUNECIRCLE", LabelLocal = "OW_RUNECIRCLE_LABEL", RadiusLocal = "OW_RUNECIRCLE_RADIUS", MakerLocal = "OW_RUNECIRCLE_MAKER",
        Table = "fork_runecircle", EffectTagPrefix = "OW_RUNE_";
    public const int DefaultAppearance = 157, DefaultHitPoints = 60;
    const float FeetToMetres = 0.3048f;

    readonly World _world;
    float _clock;
    bool _scanned;
    readonly Dictionary<uint, HashSet<string>> _held = [];

    public ForkRuneCircle(World world) { _world = world; }

    public int Order => 61;

    // ------------------------------------------------------------------ the table

    static int Row(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label").Trim().Equals(label.Trim(), StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static string Cell(World w, int row, string column) => w.Resources.TwoDA(Table).Get(row, column).Trim() is var s && s != "****" ? s : "";

    static List<string> List(string cell) => cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>The racialtypes rows a Races or Maker cell names (rows, or labels of racialtypes.2da).</summary>
    static List<int> Races(World w, string cell)
    {
        var rows = new List<int>();
        var t = w.Resources.TwoDA("racialtypes");
        foreach (var s in List(cell))
        {
            if (int.TryParse(s, out int n)) { rows.Add(n); continue; }
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Label").Equals(s, StringComparison.OrdinalIgnoreCase)) rows.Add(r);
        }
        return rows;
    }

    static bool Of(World w, Creature c, string cell) => Races(w, cell) is { Count: > 0 } races ? races.Any(c.IsRace) : true;

    /// <summary>Whether the creature is of the kind who may cut the circle (the table's Maker; empty = anyone).</summary>
    public static bool MayCut(World w, Creature maker, string label) =>
        Row(w, label) is >= 0 and var row && (Cell(w, row, "Maker").Length == 0 || Of(w, maker, Cell(w, row, "Maker")));

    /// <summary>Whether the table has a circle by that label.</summary>
    public static bool Exists(World w, string label) => Row(w, label) >= 0;

    // ------------------------------------------------------------------ making one

    /// <summary>
    /// Cuts a circle at a place: the placeable of the label, <paramref name="radiusFeet"/> wide (the table's when 0 or less). Null when there is no
    /// such circle, no such place, or the maker is not of the kind the circle needs (Maker).
    /// </summary>
    public static Placeable? Create(World w, Location at, string label, Creature? maker, int radiusFeet = 0)
    {
        int row = Row(w, label);
        if (row < 0 || w.Get(at.Area) is not Areas.Area area) return null;
        if (Cell(w, row, "Maker").Length > 0 && (maker == null || !Of(w, maker, Cell(w, row, "Maker")))) return null;
        var t = w.Resources.TwoDA(Table);
        int feet = radiusFeet > 0 ? radiusFeet : t.GetInt(row, "Radius", 10);
        int appearance = t.GetInt(row, "Appearance", DefaultAppearance);
        int hp = Math.Max(1, t.GetInt(row, "HP", DefaultHitPoints));
        string name = Cell(w, row, "Name") is { Length: > 0 } n ? n : Cell(w, row, "Label");
        var p = new Placeable { Tag = Tag, Name = new LocString(name), Appearance = appearance, Static = false, HitPoints = hp, CurrentHitPoints = hp };
        p.Template.SetInt("Appearance", appearance);
        p.Locals.Strings[LabelLocal] = Cell(w, row, "Label");
        p.Locals.Ints[RadiusLocal] = feet;
        if (maker != null) p.Locals.Ints[MakerLocal] = unchecked((int)maker.Id);
        w.Register(p);
        w.AddToArea(p, area, at.Position, GameObject.BearingFor(at.FacingDegrees * MathF.PI / 180f), exact: true, enterEvent: false);
        return p;
    }

    /// <summary>The circles of an area that still stand.</summary>
    public static IEnumerable<Placeable> Circles(Areas.Area area) =>
        area.Objects.OfType<Placeable>().Where(p => !p.IsDestroyed && p.Tag == Tag && p.CurrentHitPoints > 0 && p.Locals.Strings.ContainsKey(LabelLocal));

    /// <summary>The labels of the circles a creature stands in and gets the effect of.</summary>
    public static HashSet<string> Inside(World w, Creature c)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (c.Area is not { } area || c.IsDead) return set;
        foreach (var p in Circles(area))
        {
            string label = p.Locals.Strings[LabelLocal];
            int row = Row(w, label);
            if (row < 0 || !Of(w, c, Cell(w, row, "Races"))) continue;
            float reach = Math.Max(0, p.Locals.Ints.GetValueOrDefault(RadiusLocal)) * FeetToMetres;
            if (Vector2.Distance(new(p.Position.X, p.Position.Y), new(c.Position.X, c.Position.Y)) <= reach) set.Add(label);
        }
        return set;
    }

    // ------------------------------------------------------------------ the effects

    public void Step(float dt)
    {
        _clock += dt;
        if (_clock < 1f) return;
        _clock = 0f;
        if (!_scanned) Scan();
        var wanted = new Dictionary<uint, HashSet<string>>();
        foreach (var area in _world.Areas)
        {
            if (!Circles(area).Any()) continue;
            foreach (var c in area.Objects.OfType<Creature>())
                if (Inside(_world, c) is { Count: > 0 } set) wanted[c.Id] = set;
        }
        foreach (var (id, labels) in _held.ToList())
        {
            var now = wanted.GetValueOrDefault(id);
            if (_world.Get(id) is not Creature c) { _held.Remove(id); continue; }
            bool used = false;
            foreach (var label in labels.Where(l => now == null || !now.Contains(l)).ToList()) { Take(_world, c, label); labels.Remove(label); used |= ForkRuneCircleUse.HasUse(label); }
            if (used && c.HasPlayer) ForkRuneCircleUse.Send(_world, c);   // request 669
            if (labels.Count == 0) _held.Remove(id);
        }
        foreach (var (id, labels) in wanted)
        {
            if (_world.Get(id) is not Creature c) continue;
            if (!_held.TryGetValue(id, out var have)) _held[id] = have = new(StringComparer.OrdinalIgnoreCase);
            bool entered = false;
            foreach (var label in labels) { Lay(c, label); entered |= have.Add(label) && ForkRuneCircleUse.HasUse(label); }
            if (entered && c.HasPlayer) ForkRuneCircleUse.Send(_world, c);   // request 669
        }
    }

    /// <summary>After a load: whoever carries a circle's effect is noted, so that it is taken off when they are not inside.</summary>
    void Scan()
    {
        _scanned = true;
        foreach (var area in _world.Areas)
            foreach (var c in area.Objects.OfType<Creature>())
                foreach (var e in c.Effects)
                    if (e.Tag is { } tag && tag.StartsWith(EffectTagPrefix, StringComparison.Ordinal))
                    {
                        if (!_held.TryGetValue(c.Id, out var set)) _held[c.Id] = set = new(StringComparer.OrdinalIgnoreCase);
                        set.Add(tag[EffectTagPrefix.Length..]);
                    }
    }

    static void Take(World w, Creature c, string label)
    {
        string tag = EffectTagPrefix + label.ToUpperInvariant();
        var sys = w.System<EffectSystem>();
        foreach (var e in c.Effects.Where(e => e.Tag == tag).ToList()) sys.RemoveOnly(c, e);
    }

    void Lay(Creature c, string label)
    {
        int row = Row(_world, label);
        if (row < 0) return;
        var k = EffectConstants.Of(_world);
        string tag = EffectTagPrefix + label.ToUpperInvariant();
        var want = new List<Effect>();
        void New(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Magical, Creator = c.Id, SpellId = -1, Tag = tag };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            want.Add(e);
        }
        var t = _world.Resources.TwoDA(Table);
        if (t.GetInt(row, "Attack", 0) is > 0 and var attack) New("ATTACK_INCREASE", attack, 0);
        if (t.GetInt(row, "ACDeflect", 0) is > 0 and var ac) New("AC_INCREASE", ac, NwRules.AcDeflection, k["AC_VS_DAMAGE_TYPE_ALL"]);
        if (t.GetInt(row, "SaveAll", 0) is > 0 and var save) New("SAVING_THROW_INCREASE", NwRules.SaveAll, save, NwRules.SaveTypeAll);
        foreach (var pair in List(Cell(_world, row, "SkillMod")))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && int.TryParse(parts[1], out int amount) && amount != 0 && ForkTemplates.SkillRow(_world, parts[0]) is >= 0 and var skill)
                New(amount > 0 ? "SKILL_INCREASE" : "SKILL_DECREASE", skill, Math.Abs(amount));
        }
        foreach (var name in List(Cell(_world, row, "Immune")))
            if (ForkTemplates.Constant(k, "IMMUNITY_TYPE_", name) is { } type) New("IMMUNITY", type);
        var sys = _world.System<EffectSystem>();
        var have = c.Effects.Where(e => e.Tag == tag).ToList();
        foreach (var e in want)
        {
            var same = have.FirstOrDefault(h => h.Type == e.Type && h.Ints.Take(3).SequenceEqual(e.Ints.Take(3)));
            if (same != null) { have.Remove(same); continue; }
            sys.Apply(e, k.Permanent, c, 0);
        }
        foreach (var stale in have) sys.RemoveOnly(c, stale);
    }
}
