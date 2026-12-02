using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A creature that feels some kinds of spell used near it without seeing them: Monster Manual II's sapphire dragon's
/// sense psychoportation (p.84: any spell or power that moves a creature instantly or speeds its movement, within 100 ft.
/// + 10 ft. per caster level, no line of sight needed), and the like. Both rule sets.
/// <list type="bullet">
/// <item>The creature's int local <see cref="RadiusLocal"/> is the reach in feet (its scripts keep it up to date), and its
/// string local <see cref="GroupLocal"/> the group of fork_sensespell.2da (Group Spell) it feels; empty: TELEPORT.</item>
/// <item>A spell of the group taking effect (cast, from an item or a power) within reach of the caster, or a creature
/// moved by a jump (JumpToLocation, JumpToObject, a teleport: the engine's World.Jump) of more than
/// <see cref="JumpLocal"/> feet (module int; default 10) from or to a spot within reach, while the group feels jumps
/// (a fork_sensespell row of Spell -1), is felt: the felt creature's locals <see cref="ByLocal"/> (object),
/// <see cref="SpellLocal"/> (int, -1 a jump) and <see cref="AtLocal"/> (location) are set, the NWNX event
/// <see cref="Event"/> fires on it (CASTER, SPELL_ID) and then its OnUserDefined script runs with the event number of its
/// int local <see cref="NumberLocal"/> (default <see cref="DefaultNumber"/>).</item>
/// <item>Not by itself, nor what it does itself.</item>
/// </list>
/// </summary>
public static class ForkSenseSpells
{
    public const string Table = "fork_sensespell", DefaultGroup = "TELEPORT";
    public const string RadiusLocal = "OW_SENSE_SPELLS", GroupLocal = "OW_SENSE_GROUP", NumberLocal = "OW_SENSE_EVENT",
        JumpLocal = "OW_SENSE_JUMP_FT", ByLocal = "OW_SENSED_BY", SpellLocal = "OW_SENSED_SPELL", AtLocal = "OW_SENSED_AT";
    /// <summary>NWNX event on the creature that felt it: CASTER, SPELL_ID (-1 a jump). Not skippable.</summary>
    public const string Event = "OW_ON_SENSE_SPELL";
    public const int DefaultNumber = 7310, Jump = -1;
    const float Foot = 0.3048f;

    /// <summary>A creature felt a spell or a jump (the one that felt it, the caster or the one moved, the spell or -1).</summary>
    public static event Action<World, Creature, GameObject, int>? Felt;

    static string GroupOf(Creature c) => c.Locals.Strings.GetValueOrDefault(GroupLocal) is { Length: > 0 } g ? g : DefaultGroup;

    /// <summary>Whether the group's creatures feel the spell (-1: jumps).</summary>
    public static bool InGroup(World w, string group, int spell)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -2) == spell && t.Get(r, "Group").Trim().Equals(group, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static IEnumerable<Creature> Sensors(Areas.Area area, Vector3 at, GameObject source) =>
        area.Objects.OfType<Creature>().Where(c => c != source && !c.IsDead
            && c.Locals.Ints.GetValueOrDefault(RadiusLocal) is > 0 and var feet
            && Vector3.Distance(c.Position, at) <= feet * Foot);

    /// <summary>A spell took effect, cast by <paramref name="caster"/>.</summary>
    public static void SpellUsed(World w, GameObject caster, int spell)
    {
        if (caster.Area == null || spell < 0) return;
        foreach (var c in Sensors(caster.Area, caster.Position, caster).ToList())
            if (InGroup(w, GroupOf(c), spell)) Feel(w, c, caster, spell, new Location(caster.Area.Id, caster.Position, caster.FacingDegrees));
    }

    /// <summary>A creature was moved by a jump from <paramref name="from"/> (its old area and spot).</summary>
    public static void Jumped(World w, GameObject moved, Areas.Area? fromArea, Vector3 from)
    {
        if (moved is not Creature) return;
        float min = (w.Module.Locals.Ints.TryGetValue(JumpLocal, out int ft) ? ft : 10) * Foot;
        if (fromArea == moved.Area && Vector3.Distance(from, moved.Position) <= min) return;
        var felt = new HashSet<Creature>();
        if (fromArea != null)
            foreach (var c in Sensors(fromArea, from, moved).ToList())
                if (felt.Add(c) && InGroup(w, GroupOf(c), Jump)) Feel(w, c, moved, Jump, new Location(fromArea.Id, from, moved.FacingDegrees));
        if (moved.Area == null) return;                                         // a player's client still loading the new area
        foreach (var c in Sensors(moved.Area, moved.Position, moved).ToList())
            if (felt.Add(c) && InGroup(w, GroupOf(c), Jump)) Feel(w, c, moved, Jump, new Location(moved.Area.Id, moved.Position, moved.FacingDegrees));
    }

    static void Feel(World w, Creature c, GameObject by, int spell, Location at)
    {
        c.Locals.Objects[ByLocal] = by.Id;
        c.Locals.Ints[SpellLocal] = spell;
        c.Locals.Locations[AtLocal] = at;
        Felt?.Invoke(w, c, by, spell);
        NwnxEvent.Begin(w, Event, c)?.Add("CASTER", by).Add("SPELL_ID", spell).Fire();
        var ctx = new EventContext();
        ctx.Set("UserDefined", c.Locals.Ints.TryGetValue(NumberLocal, out int n) ? n : DefaultNumber);
        w.After(0, () => { if (!c.IsDestroyed) w.RunEvent(c, "ScriptUserDefine", ctx); });
    }

    /// <summary>Where <paramref name="o"/> is from <paramref name="from"/>, as a compass word (东, 东北 … ; 这 when on top).</summary>
    public static string Direction(GameObject from, Vector3 o)
    {
        var d = new Vector2(o.X - from.Position.X, o.Y - from.Position.Y);
        if (d.LengthSquared() < 1f) return "这";
        string[] names = { "东", "东北", "北", "西北", "西", "西南", "南", "东南" };
        int i = (int)MathF.Round(MathF.Atan2(d.Y, d.X) / (MathF.PI / 4));
        return names[(i + 8) % 8];
    }
}
