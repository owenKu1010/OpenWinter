using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The spells lying on an item (<see cref="ForkItemSpells"/>).</summary>
public static partial class OpenWinterPlugin
{
    static readonly Dictionary<string, Func<ForkItemSpells.Entry, int>> ItemSpellAnswers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Spell"] = e => e.Spell,
        ["CasterLevel"] = e => e.CasterLevel,
        ["Remaining"] = e => e.Remaining < 0 ? -1 : (int)Math.Ceiling(e.Remaining),
        ["Properties"] = e => e.Properties.Count,
    };

    public static IEnumerable<string> ItemSpellInfoNames => ItemSpellAnswers.Keys.Concat(["Count", "ItemCasterLevel", "DispelDC"]);

    /// <summary>
    /// ItemSpellInfo (push the item, the spell's index from 0, then the name; pops the status, then the number). "Count"
    /// and "ItemCasterLevel" are about the item and ignore the index; "DispelDC" is what a dispel check must reach (接口 324).
    /// </summary>
    [NwnxFunc("OpenWinter", "ItemSpellInfo")]
    static void ItemSpellInfo(NwnxCall n)
    {
        string name = n.PopString();
        int index = n.PopInt();
        if (n.PopObject<Item>() is not { } item) { Answer(n, null); return; }
        if (name.Equals("ItemCasterLevel", StringComparison.OrdinalIgnoreCase)) { Answer(n, ForkItemSpells.ItemCasterLevel(n.World, item)); return; }
        var list = ForkItemSpells.List(n.World, item);
        if (name.Equals("Count", StringComparison.OrdinalIgnoreCase)) { Answer(n, list.Count); return; }
        if (name.Equals("DispelDC", StringComparison.OrdinalIgnoreCase))
        {
            Answer(n, index >= 0 && index < list.Count ? ForkItemSpells.DispelDC(item, list[index]) : null);
            return;
        }
        Answer(n, index >= 0 && index < list.Count && ItemSpellAnswers.TryGetValue(name, out var ask) ? ask(list[index]) : null);
    }

    /// <summary>
    /// ItemSpellCaster (push the item, then the spell's index; pops the status, then the caster's name as it was when the
    /// spell was cast, then the caster, OBJECT_INVALID when gone).
    /// </summary>
    [NwnxFunc("OpenWinter", "ItemSpellCaster")]
    static void ItemSpellCaster(NwnxCall n)
    {
        int index = n.PopInt();
        var list = n.PopObject<Item>() is { } item ? ForkItemSpells.List(n.World, item) : null;
        var e = list != null && index >= 0 && index < list.Count ? list[index] : null;
        n.PushObject(e != null && n.World.Get(e.Caster) is { IsDestroyed: false } ? e.Caster : GameObject.InvalidId);
        n.Push(e?.CasterName ?? "");
        n.Push(e != null ? 1 : 2);
    }

    /// <summary>ItemSpellRemove (push the item, then the spell's index; pops 1 ended, 2 no such spell): what dispelling it does.</summary>
    [NwnxFunc("OpenWinter", "ItemSpellRemove")]
    static void ItemSpellRemove(NwnxCall n)
    {
        int index = n.PopInt();
        n.Push(n.PopObject<Item>() is { } item && ForkItemSpells.Remove(n.World, item, index) ? 1 : 2);
    }
}

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// DetectBlocked (push the caster, then the thing to detect; pops 1 stopped, 2 it reaches): whether a detection
    /// spell is stopped on the way (Rules.ForkDetection: thick walls, marked doors and placeables).
    /// </summary>
    [NwnxFunc("OpenWinter", "DetectBlocked")]
    static void DetectBlocked(NwnxCall n)
    {
        var to = n.PopObject();
        var from = n.PopObject();
        n.Push(from == null || to == null || Rules.ForkDetection.Blocked(n.World, from, to) ? 1 : 2);
    }

    /// <summary>DetectBlockedAt (push the area, then the two points; pops 1 stopped, 2 it reaches): the same between two points.</summary>
    [NwnxFunc("OpenWinter", "DetectBlockedAt")]
    static void DetectBlockedAt(NwnxCall n)
    {
        var to = n.PopVector();
        var from = n.PopVector();
        n.Push(n.PopObject<Areas.Area>() is { } area && !Rules.ForkDetection.Blocked(n.World, area, from, to) ? 2 : 1);
    }

    /// <summary>
    /// CastAdvance (push the creature, the class whose levels raise spellcasting, the spellcasting class; pops the
    /// status, then the levels the first gave the second by the player's choice — classes.2da ForkCastAdvance).
    /// </summary>
    [NwnxFunc("OpenWinter", "CastAdvance")]
    static void CastAdvance(NwnxCall n)
    {
        int target = n.PopInt(), provider = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? CreatureRules.CastAdvanceLevels(c, provider, target) : null);
    }

    /// <summary>
    /// SpellTurning (push the creature, the spell levels, the caster level, a tag, 1 if it ends with the first spell it
    /// takes, the seconds it lasts or 0; pops 1): gives the creature spell turning (Rules.ForkSpellTurning), in place
    /// of any it had. 0 levels ends it.
    /// </summary>
    [NwnxFunc("OpenWinter", "SpellTurning")]
    static void SpellTurning(NwnxCall n)
    {
        float seconds = n.PopFloat();
        bool one = n.PopInt() != 0;
        string tag = n.PopString();
        int casterLevel = n.PopInt(), levels = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        Rules.ForkSpellTurning.Give(n.World, c, levels, casterLevel, tag, one, seconds);
        n.Push(1);
    }

    /// <summary>SpellTurningLeft (push the creature; pops the status, then the spell levels its turning still takes, 0 with none).</summary>
    [NwnxFunc("OpenWinter", "SpellTurningLeft")]
    static void SpellTurningLeft(NwnxCall n) =>
        Answer(n, n.PopObject<Creature>() is { } c ? Rules.ForkSpellTurning.Left(n.World, c) : null);

    /// <summary>SpellTurningEnd (push the creature, a tag or ""; pops 1 when a turning ended, 2 otherwise): ends the creature's spell turning, only the tagged one when a tag is given.</summary>
    [NwnxFunc("OpenWinter", "SpellTurningEnd")]
    static void SpellTurningEnd(NwnxCall n)
    {
        string tag = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Rules.ForkSpellTurning.Clear(c, tag) ? 1 : 2);
    }
}
