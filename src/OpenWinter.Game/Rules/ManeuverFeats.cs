using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Martial maneuvers are known by the class's spellbook alone (<see cref="CreatureClass.KnownSpells"/>); the character has
/// no feat for them, so its feat list, sheet and level-up aren't full of them. The feat a maneuver has in PRC's tables
/// (cls_move_*, FeatID) is still what it is called by: PRC's scripts ask for it (GetHasManeuver) and using it casts the
/// maneuver. So for that feat "has it" means "the book holds it" (<see cref="Known"/>).
/// </summary>
public static class ManeuverFeats
{
    // Weak keys: a world replaced by loading a save must stay collectable.
    static readonly ConditionalWeakTable<World, Dictionary<int, PrcManeuver>> ByFeat = [];

    static Dictionary<int, PrcManeuver> Table(World w) => ByFeat.GetValue(w, w =>
    {
        var map = new Dictionary<int, PrcManeuver>();
        foreach (int cls in PrcManeuvers.Classes)
            foreach (var m in PrcManeuvers.Catalog(w, cls)) map.TryAdd(m.Feat, m);
        return map;
    });

    const string SkinDone = "OW_MANEUVERS_MOVED";

    public static bool IsManeuver(World w, int feat) => Table(w).ContainsKey(feat);

    /// <summary>Whether the feat is a maneuver's and the book of one of the creature's classes holds that maneuver.</summary>
    public static bool Known(World w, Creature c, int feat)
    {
        if (!Table(w).TryGetValue(feat, out var m)) return false;
        foreach (var cc in c.Classes)
            if (PrcManeuvers.Exists(w, cc.Class) && PrcManeuvers.Catalog(w, cc.Class).Contains(m)
                && cc.KnownSpells.Any(level => level.Contains(m.Spell))) return true;
        return false;
    }

    /// <summary>
    /// Whether a book answers for the feat: it is a maneuver of a class the creature has. Then what PRC left on the
    /// creature skin or the feat list doesn't count (a swapped maneuver would come back by it).
    /// </summary>
    public static bool BookDecides(World w, Creature c, int feat)
    {
        if (!Table(w).TryGetValue(feat, out var m)) return false;
        foreach (var cc in c.Classes)
            if (PrcManeuvers.Exists(w, cc.Class) && PrcManeuvers.Catalog(w, cc.Class).Contains(m)) return true;
        return false;
    }

    /// <summary>The maneuver feats the creature's books stand for.</summary>
    public static IEnumerable<int> All(World w, Creature c) =>
        c.Classes.Where(cc => PrcManeuvers.Exists(w, cc.Class)).SelectMany(cc => PrcManeuvers.Known(w, c, cc.Class)).Distinct();

    /// <summary>
    /// Brings a character that has maneuvers as feats (an older save, or PRC's own engine) over: each goes into the book
    /// of its class, and then off the feat list. A maneuver feat of a class the character doesn't have stays as it is.
    /// Nothing is lost by it: the book says the same, and an older version of this fork makes the feats again from it.
    /// </summary>
    public static void Migrate(World w, Creature c)
    {
        HashSet<int>? bonus = null;
        bool martial = false;
        foreach (var cc in c.Classes)
        {
            if (!PrcManeuvers.Exists(w, cc.Class)) continue;
            // PRC keeps them on the creature skin; those are taken over once, since they stay there.
            bonus ??= c.Locals.Ints.ContainsKey(SkinDone) ? [] : CreatureRules.BonusFeats(w, c).ToHashSet();
            martial = true;
            foreach (var m in PrcManeuvers.Catalog(w, cc.Class))
            {
                bool own = c.Feats.Contains(m.Feat);
                if (m.Spell < 0 || !own && !bonus.Contains(m.Feat)) continue;
                if (!cc.KnownSpells.Any(level => level.Contains(m.Spell))) cc.KnownSpells[Math.Clamp(m.Level, 0, 9)].Add(m.Spell);
                if (own) c.Feats.RemoveAll(f => f == m.Feat);
            }
        }
        if (martial) c.Locals.Ints[SkinDone] = 1;
    }
}
