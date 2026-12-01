using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// A cleric's domain spells. The class's slot table already counts the domain slot (a first-level cleric has 2 of level
/// 1), so there is no slot to add: by the book one slot of each level the domains have a spell for is kept for a domain
/// spell. Under classic rules, as in the original game, domain spells can take any of the level's slots.
/// </summary>
public static class DomainSlots
{
    /// <summary>Whether a slot other than <paramref name="slot"/> holds a spell prepared as a domain spell.</summary>
    public static bool Marked(Creature c, int classIndex, int level, int slot)
    {
        var list = c.Classes[classIndex].Memorized[level];
        return Enumerable.Range(0, list.Count).Any(i => i != slot && list[i].Spell >= 0 && c.DomainSlots.Contains((classIndex, level, i)));
    }

    /// <summary>Whether a slot of that level is kept for a domain spell.</summary>
    public static bool Reserves(World w, Creature c, int classIndex, int level) =>
        w.Pnp(PnpRule.DomainSlot) && !w.FiveESpellPrep && SpellbookRequests.Preparable(w, c, classIndex, level, domainSlot: true).Count > 0;

    /// <summary>Why the spell can't go in that slot: the level's domain slot is taken, or it would be the last one left.</summary>
    public static string? Refuses(World w, Creature c, int classIndex, int level, int slot, bool domain)
    {
        if (!Reserves(w, c, classIndex, level)) return null;
        if (domain) return Marked(c, classIndex, level, slot) ? "You can prepare one domain spell of each level." : null;
        var list = c.Classes[classIndex].Memorized[level];
        int others = Enumerable.Range(0, list.Count).Count(i => i != slot && list[i].Spell >= 0 && !c.DomainSlots.Contains((classIndex, level, i)));
        return others < CreatureRules.SpellSlots(w, c, c.Classes[classIndex].Class, level) - 1 ? null
            : "One slot of each level is kept for a domain spell.";
    }
}
