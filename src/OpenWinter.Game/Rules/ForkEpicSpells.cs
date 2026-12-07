using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Developing epic spells in the engine (Epic Level Handbook p. 71) in place of the epic spell page of PRC8's handbook.
/// <para>
/// A character with Epic Spellcasting who has access to all a spell's seeds pays its gold, experience and time and
/// then knows it: no die is rolled and no spell book is needed. Casting stays PRC8's (its ss_ep_* scripts), so what is
/// known, which spells sit on the radial menu and the slots are kept where PRC8 keeps them.
/// </para>
/// </summary>
public static class ForkEpicSpells
{
    public const string Table = "epicspells", SeedTable = "epicspellseeds";
    public const int Feat = ClassResources.FeatEpicSpellcasting;
    public const int RadialMax = 7, GoldPerDc = 9000, GoldPerXp = 25, GoldPerDay = 50000;
    public const string KnownVariable = "EpicSpellKnown_", SeedVariable = "EpicSeedKnown_", ContingentRezLocal = "nContingentRez";

    public enum Error { None, Off, NotCaster, Spell, Known, Seeds, Prerequisite, Gold, Experience, InCombat, Unknown, RadialFull, NotOnRadial, Nothing, Disabled }

    public static string Text(Error e) => e switch
    {
        Error.Off => "The engine's epic spell development is switched off.",
        Error.NotCaster => "You need Epic Spellcasting to develop epic spells.",
        Error.Spell => "There is no such epic spell.",
        Error.Known => "You have already developed that spell.",
        Error.Seeds => "You don't have all of the spell's seeds.",
        Error.Prerequisite => "You lack something the spell requires.",
        Error.Gold => "You don't have the gold to develop it.",
        Error.Experience => "Developing it would cost you a level.",
        Error.InCombat => "You can't do that while fighting.",
        Error.Unknown => "You haven't developed that spell.",
        Error.RadialFull => "Only seven epic spells can be on the radial menu.",
        Error.NotOnRadial => "That spell isn't on the radial menu.",
        Error.Nothing => "You have no contingent resurrection to release.",
        Error.Disabled => "This module does not allow developing epic spells.",
        _ => "",
    };

    public static bool Enabled(World w) => ForkSystems.On(w, ForkSystems.EpicSpells);

    public static bool Caster(World w, Creature c) => CreatureRules.HasFeat(w, c, Feat, ignoreUses: true);

    /// <summary>A row of epicspells.2da: the cast and research feats, the development DC and what it asks for.</summary>
    public sealed record Spell(int Row, int Feat, int ResearchFeat, int RadialProperty, int Dc, int CastingXp, string School, int[] Seeds, int[] Requires);

    public sealed record Seed(int Row, int Feat, int Dc);

    public static IEnumerable<Spell> Spells(World w)
    {
        var t = w.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
            if (Get(w, row) is { } spell) yield return spell;
    }

    public static Spell? Get(World w, int row)
    {
        var t = w.Resources.TwoDA(Table);
        if (row < 0 || row >= t.RowCount) return null;
        int feat = t.GetInt(row, "SpellFeatID", -1), dc = t.GetInt(row, "DC", -1);
        if (feat <= 0 || dc <= 0) return null;
        int[] Numbers(string column, int count, int least) => Enumerable.Range(1, count)
            .Select(i => t.GetInt(row, column + i, -1)).Where(v => v >= least).ToArray();
        return new Spell(row, feat, t.GetInt(row, "ResFeatID", -1), t.GetInt(row, "SpellFeatIPID", -1), dc, t.GetInt(row, "CastingXP", 0),
            t.Get(row, "School"), Numbers("PrereqSeed", 5, 0), Numbers("Prereq", 4, 1));
    }

    public static IEnumerable<Seed> Seeds(World w)
    {
        var t = w.Resources.TwoDA(SeedTable);
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "FeatID", -1) is > 0 and var feat) yield return new Seed(row, feat, t.GetInt(row, "DC", 0));
    }

    public static bool Knows(World w, Creature c, Spell s) =>
        PrcPsionics.Read(w, c, KnownVariable + s.Row) != 0 || s.ResearchFeat > 0 && CreatureRules.HasFeat(w, c, s.ResearchFeat, ignoreUses: true);

    public static bool KnowsSeed(World w, Creature c, int seed)
    {
        if (PrcPsionics.Read(w, c, SeedVariable + seed) != 0) return true;
        int feat = w.Resources.TwoDA(SeedTable).GetInt(seed, "FeatID", -1);
        return feat > 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
    }

    static bool Has(World w, Creature c, int feat)
    {
        // A requirement that is another epic spell's cast feat asks for the spell, wherever its feat is just now.
        if (Spells(w).FirstOrDefault(s => s.Feat == feat) is { } other) return Knows(w, c, other);
        return CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
    }

    static int Switch(World w, string name, int otherwise) =>
        w.Module.Locals.Ints.GetValueOrDefault(name) is > 0 and var v ? v : otherwise;

    public static int GoldCost(World w, Spell s) => s.Dc * Switch(w, "PRC_EPIC_GOLD_MULTIPLIER", GoldPerDc);
    public static int XpCost(World w, Spell s) => GoldCost(w, s) / Switch(w, "PRC_EPIC_XP_FRACTION", GoldPerXp);
    /// <summary>One day for every 50,000 gp, rounded up.</summary>
    public static int Days(World w, Spell s) => (GoldCost(w, s) + GoldPerDay - 1) / GoldPerDay;

    public static bool LearningAllowed(World w) => w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_CONVO_LEARNING_DISABLE") == 0;

    public static Error Check(World w, Creature c, int row)
    {
        if (!Enabled(w)) return Error.Off;
        if (!Caster(w, c) || c.IsDead) return Error.NotCaster;
        if (!LearningAllowed(w)) return Error.Disabled;
        if (Get(w, row) is not { } s) return Error.Spell;
        if (Knows(w, c, s)) return Error.Known;
        if (!s.Seeds.All(seed => KnowsSeed(w, c, seed))) return Error.Seeds;
        if (!s.Requires.All(feat => Has(w, c, feat))) return Error.Prerequisite;
        if (c.Gold < GoldCost(w, s)) return Error.Gold;
        if (c.Experience - XpCost(w, s) < ItemCrafting.XpFloor(w, c)) return Error.Experience;
        if (w.System<SkillSystem>().InCombat(c)) return Error.InCombat;
        return Error.None;
    }

    /// <summary>Develops a spell: pays, lets the days pass (only where one player plays) and records it as known.</summary>
    public static Error Develop(World w, Creature c, int row)
    {
        var error = Check(w, c, row);
        if (error != Error.None) return error;
        var s = Get(w, row)!;
        int gold = GoldCost(w, s), xp = XpCost(w, s), days = Days(w, s);
        if (!w.Inventory.ChangeGold(c, -gold)) return Error.Gold;
        CreatureRules.SetXP(w, c, c.Experience - xp);
        if (w.AllObjects.OfType<Creature>().Count(p => p is { IsPC: true, HasPlayer: true }) <= 1) w.Clock.AddHours(24 * days);
        PrcPsionics.Write(w, c, KnownVariable + row, 1);
        return Error.None;
    }

    public static bool OnRadial(World w, Creature c, Spell s) => CreatureRules.HasFeat(w, c, s.Feat, ignoreUses: true);

    public static int RadialCount(World w, Creature c) => Spells(w).Count(s => OnRadial(w, c, s));

    /// <summary>Puts a known spell's cast feat on the character's skin, or takes it off (GiveFeat and TakeFeat).</summary>
    public static Error SetRadial(World w, Creature c, int row, bool on)
    {
        if (!Enabled(w)) return Error.Off;
        if (Get(w, row) is not { RadialProperty: > 0 } s) return Error.Spell;
        if (w.System<SkillSystem>().InCombat(c)) return Error.InCombat;
        if (on)
        {
            if (!Knows(w, c, s)) return Error.Unknown;
            if (OnRadial(w, c, s)) return Error.None;
            if (RadialCount(w, c) >= RadialMax) return Error.RadialFull;
            if (PrcPsionicLearning.Skin(w, c) is not { } skin) return Error.Spell;
            PrcPsionicLearning.Grant(w, skin, s.RadialProperty);
            return Error.None;
        }
        var worn = c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);
        var property = worn?.Properties.FirstOrDefault(p => p.Type == NwRules.IpBonusFeat && p.SubType == s.RadialProperty);
        if (property == null) return Error.NotOnRadial;
        w.System<EffectSystem>().RemoveItemProperty(worn!, property);
        return Error.None;
    }

    public static bool HasContingentRez(Creature c) => c.Locals.Ints.GetValueOrDefault(ContingentRezLocal) != 0;

    /// <summary>Lets a contingent resurrection go; its own script then gives the slot back.</summary>
    public static Error ReleaseContingentRez(World w, Creature c)
    {
        if (!Enabled(w)) return Error.Off;
        if (!HasContingentRez(c)) return Error.Nothing;
        c.Locals.Ints.Remove(ContingentRezLocal);
        c.Locals.Touch(ContingentRezLocal);
        return Error.None;
    }
}
