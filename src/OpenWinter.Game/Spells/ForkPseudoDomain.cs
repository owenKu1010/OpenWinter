using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Pseudo-domains (request 552): a spontaneous caster (a class that doesn't prepare: sorcerer-style, known spells) has domains of its own whose
/// spells it casts from slots kept for them, as a cleric casts domain spells from the domain slot. fork_pseudodomain.2da: Class (classes.2da
/// row), Slots (extra casts a day at each spell level it can cast, default 1), Domains (domains.2da rows, ';', that every character of the
/// class has; may be empty). A character's own are the creature string <see cref="ChosenLocal"/><c>&lt;class&gt;</c> (';' domains.2da rows, set
/// when the player picks them) and the domains a class variant gives (fork_variant DomainGive). A domain's spell of a level (domains.2da Level_1–9,
/// or fork_dom_pnp's under the tabletop rules) is castable from that level's pseudo-domain slot, known or not: the spell is picked when it is
/// cast. The pool of a level is used up one a cast (<see cref="UsedLocal"/>) and filled again by a rest. Metamagic raises the level of the
/// slot as it does elsewhere. A class that prepares its spells has the cleric's domain slots (ForkVariantEffects.DomainSlot) instead.
/// </summary>
public static class ForkPseudoDomain
{
    public const string Table = "fork_pseudodomain", ChosenLocal = "OW_PSDOM_", UsedLocal = "OW_PSDOM_USED_";

    static (int Slots, List<int> Domains)? Row(World w, int cls)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Class", -1) == cls)
                return (Math.Max(0, t.GetInt(r, "Slots", 1)), Numbers(t.Get(r, "Domains")));
        return null;
    }

    static List<int> Numbers(string cell) =>
        cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.TryParse(s, out int n) ? n : -1).Where(n => n >= 0).ToList();

    /// <summary>The creature's pseudo-domains of a class: the table's, the ones it picked and a variant's.</summary>
    public static List<int> Domains(World w, Creature c, int cls)
    {
        if (Row(w, cls) is not { } row) return [];
        var list = new List<int>(row.Domains);
        foreach (int d in Numbers(c.Locals.Strings.GetValueOrDefault(ChosenLocal + cls) ?? "").Concat(Progression.ForkVariantEffects.ExtraDomains(w, c, cls)))
            if (!list.Contains(d)) list.Add(d);
        return list;
    }

    /// <summary>The pseudo-domain slots a day at a spell level: the class's Slots where it can cast that level, else 0.</summary>
    public static int Pool(World w, Creature c, int cls, int level) =>
        level is >= 1 and <= 9 && Row(w, cls) is { } row && CreatureRules.SpellSlots(w, c, cls, level) > 0 ? row.Slots : 0;

    public static int Left(World w, Creature c, int cls, int level) =>
        Math.Max(0, Pool(w, c, cls, level) - c.Locals.Ints.GetValueOrDefault(UsedLocal + cls + "_" + level));

    /// <summary>The level at which one of the creature's pseudo-domains gives the spell, or -1.</summary>
    public static int DomainLevel(World w, Creature c, int cls, int spell)
    {
        var domains = Domains(w, c, cls);
        if (domains.Count == 0) return -1;
        for (int level = 1; level <= 9; level++)
            if (domains.Any(d => ForkDomainSpells.Spell(w, d, level) == spell)) return level;
        return -1;
    }

    /// <summary>A slot for the spell from the class's pseudo-domain slots, or null.</summary>
    public static SpellSlot? Find(World w, Creature c, int ci, int spell, int meta)
    {
        var cc = c.Classes[ci];
        if (Row(w, cc.Class) == null || DomainLevel(w, c, cc.Class, spell) is not (>= 1 and var level)) return null;
        int m = meta == SpellSlots.MetaAny ? NwRules.MetaNone : meta;
        if (!SpellSlots.AllowsMeta(w, spell, m)) return null;
        if (m != NwRules.MetaNone && !ForkMetaMagic.HasFeats(w, c, m)) return null;
        if (w.Pnp(PnpRule.Metamagic) && (m & NwRules.MetaQuicken) != 0) return null;
        int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
        if (slotLevel > 9 || Left(w, c, cc.Class, slotLevel) <= 0) return null;
        return new SpellSlot { Kind = SlotKind.Known, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, PseudoDomain = true, Domain = true };
    }

    public static void Spend(Creature c, SpellSlot slot)
    {
        string key = UsedLocal + slot.Class + "_" + slot.SlotLevel;
        c.Locals.Ints[key] = c.Locals.Ints.GetValueOrDefault(key) + 1;
        c.Locals.Touch(key);
    }

    public static void GiveBack(Creature c, SpellSlot slot)
    {
        string key = UsedLocal + slot.Class + "_" + slot.SlotLevel;
        if (c.Locals.Ints.GetValueOrDefault(key) <= 1) c.Locals.Ints.Remove(key); else c.Locals.Ints[key]--;
        c.Locals.Touch(key);
    }

    /// <summary>A rest fills the slots up again.</summary>
    public static void Rest(Creature c)
    {
        foreach (var key in c.Locals.Ints.Keys.Where(k => k.StartsWith(UsedLocal, StringComparison.Ordinal)).ToList())
        {
            c.Locals.Ints.Remove(key);
            c.Locals.Touch(key);
        }
    }
}
