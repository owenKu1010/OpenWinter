using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 696 G, the Chosen of Deneir's Song of Deneir (WotC web article, "Chosen of Deneir"): a template lets a prepared class
/// cast its spells without preparing them. fork_template column CastMode = "SONG:class rows" (";"). Such a cast takes at least a
/// full round. The class's spells per day are still its limit, prepared and sung casts together; each spell beyond it, at that
/// level, asks a Constitution check (DC 18 + spell level + spells already cast beyond the limit since resting), or the caster is
/// dazed for an hour and can't cast spells above 4th level for as many weeks as that spell's level. Tabletop rules.
/// </summary>
public static class ForkSongCast
{
    /// <summary>Creature int, then class_level: the spells sung since resting.</summary>
    public const string CastLocal = "OW_SONG_CAST_";
    /// <summary>Creature int: spells cast beyond the day's limit since resting.</summary>
    public const string OverLocal = "OW_SONG_OVER";
    /// <summary>Creature int: the calendar hour until which no spell above 4th level can be cast.</summary>
    public const string BanLocal = "OW_SONG_BAN";

    public static bool Has(World w, Creature c, int cls)
    {
        if (!c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal) || !ForkClassRules.Pnp(w)) return false;
        var t = w.Resources.TwoDA(ForkTemplates.Table);
        foreach (var label in ForkTemplates.Of(c))
        {
            if (ForkTemplates.Row(w, label) is not (>= 0 and var row)) continue;
            var cell = t.Get(row, "CastMode").Trim();
            if (!cell.StartsWith("SONG:", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var part in cell[5..].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(part, out int named) && named == cls) return true;
        }
        return false;
    }

    /// <summary>A headache's ban holds: no spell of this level.</summary>
    public static bool Banned(World w, Creature c, int spellLevel) =>
        spellLevel > 4 && c.Locals.Ints.GetValueOrDefault(BanLocal) is > 0 and var until && w.Clock.TotalHours < until;

    /// <summary>The slot a sung cast of the spell by that class would use; null when the song can't give it.</summary>
    public static SpellSlot? Find(World w, Creature c, int ci, int spell, int meta, int domainLevel)
    {
        var cc = c.Classes[ci];
        if (!Has(w, c, cc.Class) || !CreatureRules.MemorizesSpells(w, cc.Class)) return null;
        int level = domainLevel > 0 ? -1 : CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
        if (level < 0)
            for (int d = 1; d <= 9 && level < 0; d++)
                if ((domainLevel <= 0 || d == domainLevel) && ForkDomainSpells.Grants(w, c, cc, d, spell)) level = d;
        if (level is < 0 or > 9) return null;
        int m = meta == SpellSlots.MetaAny ? NwRules.MetaNone : meta;
        if (!SpellSlots.AllowsMeta(w, spell, m) || (m & NwRules.MetaQuicken) != 0) return null;
        if (m != NwRules.MetaNone && !ForkMetaMagic.HasFeats(w, c, m)) return null;
        int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
        if (slotLevel > 9 || CreatureRules.SpellSlots(w, c, cc.Class, slotLevel) <= 0) return null;
        return new SpellSlot
        {
            Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = -1,
            SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, Song = true,
        };
    }

    /// <summary>The spells cast at a slot level since resting: prepared ones used up and sung ones.</summary>
    public static int Used(World w, Creature c, int ci, int level)
    {
        var cc = c.Classes[ci];
        int prepared = w.FiveESpellPrep ? CreatureRules.SpellSlots(w, c, cc.Class, level) - CreatureRules.SlotsLeft(w, c, ci, level)
            : cc.Memorized[level].Count(m => m.Spell >= 0 && !m.Ready);
        return prepared + c.Locals.Ints.GetValueOrDefault(CastLocal + cc.Class + "_" + level);
    }

    /// <summary>A slot of the class was spent (sung or prepared): count it, and past the day's limit the headache may come.</summary>
    public static void Spent(World w, Creature c, SpellSlot slot)
    {
        if (slot.Kind != SlotKind.Memorized || slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count || !Has(w, c, slot.Class)) return;
        if (slot.Song) Count(c, slot, 1);
        if (Used(w, c, slot.ClassIndex, slot.SlotLevel) <= CreatureRules.SpellSlots(w, c, slot.Class, slot.SlotLevel)) return;
        int before = c.Locals.Ints.GetValueOrDefault(OverLocal);
        c.Locals.Ints[OverLocal] = before + 1;
        int roll = Random.Shared.Next(20) + 1;
        int total = roll + CreatureRules.AbilityModifier(w, c, 2) + ForkClassRules.AbilityCheck(w, c, 2, rolled: true);
        int dc = 18 + slot.SpellLevel + before;
        w.Output?.SendMessage(c, $"Constitution check against the headache: {total} against DC {dc}.");
        if (total >= dc) return;
        var k = Scripting.EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Scripting.Effect { Type = CombatK.EffectDazed, SubType = k.Supernatural, Creator = c.Id }, k.Temporary, c, w.Clock.MinutesPerHour * 60f);
        if (slot.SpellLevel > 0)
            c.Locals.Ints[BanLocal] = (int)Math.Max(c.Locals.Ints.GetValueOrDefault(BanLocal), w.Clock.TotalHours + slot.SpellLevel * 7 * 24);
        w.Output?.SendMessage(c, "A splitting headache: you are dazed.");
    }

    /// <summary>A spent sung slot is given back.</summary>
    public static void Restored(Creature c, SpellSlot slot) { if (slot.Song) Count(c, slot, -1); }

    static void Count(Creature c, SpellSlot slot, int by)
    {
        string key = CastLocal + slot.Class + "_" + slot.SlotLevel;
        int now = c.Locals.Ints.GetValueOrDefault(key) + by;
        if (now > 0) c.Locals.Ints[key] = now;
        else c.Locals.Ints.Remove(key);
    }

    public static void Rest(Creature c)
    {
        foreach (var key in c.Locals.Ints.Keys.Where(k => k == OverLocal || k.StartsWith(CastLocal, StringComparison.Ordinal)).ToList())
            c.Locals.Ints.Remove(key);
    }
}
