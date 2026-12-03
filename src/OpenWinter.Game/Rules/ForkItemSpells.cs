using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The spells lying on an item: a property a spell's script adds remembers which spell it was, at what caster level and
/// who cast it (by id and by name, for when the caster is gone), so Analyze Dweomer, Identify and Dispel Magic can ask.
/// The properties one cast added count as one spell. Kept under both rule sets; the classic rules read none of it.
/// </summary>
public static class ForkItemSpells
{
    /// <summary>An item's own caster level when its maker wrote one (a local on the item).</summary>
    public const string LocalItemLevel = "OW_ITEM_CL";

    const int PropAcBonus = 1, PropEnhancement = 6, PropCastSpell = 15;

    public sealed record Entry(int Spell, int CasterLevel, uint Caster, string CasterName, double Remaining, List<ItemProperty> Properties);

    /// <summary>Marks a property just added by a script with the cast that script belongs to; one a script filled in itself (PackIP) keeps its spell.</summary>
    public static void Stamp(World w, ItemProperty ip, GameObject? self, EventContext? ev)
    {
        var casts = w.System<ForkCasts>();
        int id = casts.Current(self, ev);
        if (casts.Find(id) is not { } cast) return;
        if (ip.SpellId >= 0 && ip.SpellId != cast.Spell) return;
        ip.SpellId = cast.Spell;
        ip.CasterLevel = cast.CasterLevel;
        ip.CastId = id;
        if (ip.Creator == GameObject.InvalidId) ip.Creator = cast.Caster;
        if (w.Get(ip.Creator) is { } caster) ip.CreatorName = caster.DisplayName(w.Resources.Talk);
    }

    /// <summary>The spells on the item, oldest first (the one its OW_DISPEL_LAST names at the end): properties from a spell, grouped by cast (by spell and caster when the cast isn't known).</summary>
    public static List<Entry> List(World w, Item item)
    {
        var k = EffectConstants.Of(w);
        var list = new List<Entry>();
        var keys = new List<(int Cast, int Spell, uint Caster)>();
        foreach (var p in item.Properties)
        {
            if (p.SpellId < 0) continue;
            double left = p.DurationType == k.Temporary ? Math.Max(0, p.ExpiresAt - w.RuleTime) : -1;
            var key = p.CastId > 0 ? (p.CastId, p.SpellId, 0u) : (0, p.SpellId, p.Creator);
            int at = keys.IndexOf(key);
            if (at < 0)
            {
                keys.Add(key);
                list.Add(new Entry(p.SpellId, p.CasterLevel, p.Creator, p.CreatorName, left, new() { p }));
                continue;
            }
            var e = list[at];
            e.Properties.Add(p);
            // The spell lasts as long as the last of what it left; permanent if any of it is.
            if (e.Remaining >= 0 && (left < 0 || left > e.Remaining)) list[at] = e with { Remaining = left };
        }
        // 接口 324 (XPH Dispelling Buffer on an item): the spell the item's OW_DISPEL_LAST names is checked last.
        if (item.Locals.Ints.GetValueOrDefault(EffectSystem.DispelLastLocal) is > 0 and var last)
            list = list.OrderBy(e => e.Spell == last ? 1 : 0).ToList();
        return list;
    }

    /// <summary>
    /// 接口 324: the DC a dispel check (d20 + the dispeller's caster level) must reach to end the spell: 11 + its caster
    /// level + the item's OW_DISPEL_DC, as for the effects on a creature (接口 292).
    /// </summary>
    public static int DispelDC(Item item, Entry e) => 11 + e.CasterLevel + item.Locals.Ints.GetValueOrDefault(EffectSystem.DispelDcLocal);

    /// <summary>Ends the nth spell on the item (what a dispel does): its properties go. False when there is no such spell.</summary>
    public static bool Remove(World w, Item item, int index)
    {
        var list = List(w, item);
        if (index < 0 || index >= list.Count) return false;
        item.Properties.RemoveAll(list[index].Properties.Contains);
        item.Reprice();
        w.MarkChanged(item);
        return true;
    }

    /// <summary>
    /// The item's own caster level (DMG ch. 7): what its maker wrote (<see cref="LocalItemLevel"/>), else the highest of
    /// its cast-spell properties' caster levels and three times its enhancement or armour bonus; 0 for an item with none.
    /// Properties a spell left on it don't count.
    /// </summary>
    public static int ItemCasterLevel(World w, Item item)
    {
        if (item.Locals.Ints.GetValueOrDefault(LocalItemLevel) is > 0 and var written) return written;
        var iprp = w.Resources.TwoDA("iprp_spells");
        int level = 0;
        foreach (var p in item.Properties)
        {
            if (p.SpellId >= 0) continue;
            level = Math.Max(level, p.Type switch
            {
                PropCastSpell => iprp.GetInt(p.SubType, "CasterLvl"),
                PropEnhancement or PropAcBonus => 3 * p.CostTableValue,
                _ => 0,
            });
        }
        return level;
    }
}
