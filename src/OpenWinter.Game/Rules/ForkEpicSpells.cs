using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Developing epic spells in the engine (Epic Level Handbook p. 71) in place of the epic spell page of PRC8's handbook.
/// <para>
/// A character with Epic Spellcasting who has access to all a spell's seeds pays its gold, experience and time and
/// then knows it: no die is rolled and no spell book is needed. The effects are PRC8's (its ss_ep_* scripts) except those in
/// <see cref="ForkEpicReadyMade"/>, so what is
/// known, which spells sit on the radial menu and the slots are kept where PRC8 keeps them.
/// </para>
/// <para>
/// Casting a player's spell is judged by the book before the script runs (<see cref="Judge"/>): Spellcraft against the
/// spell's DC, 10 taken out of combat when that is enough, +5 for a specialist of the spell's school and -15 for one who
/// gave that school up; spell focus neither lowers the DC nor raises the save DC, and the spell counts as 10th level. A failure uses the slot and the script does not run. There are
/// no more slots than a tenth of the Knowledge ranks (<see cref="ClassResources.EpicSlotLimit"/>).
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

    const string StandInWords = "The game can only act that spell out in part, and the rules page has that switched off.";

    public static bool Enabled(World w) => ForkSystems.On(w, ForkSystems.EpicSpells);

    public static bool Caster(World w, Creature c) => CreatureRules.HasFeat(w, c, Feat, ignoreUses: true);

    /// <summary>A row of epicspells.2da: the cast and research feats, the development DC and what it asks for.</summary>
    public sealed record Spell(int Row, int Feat, int ResearchFeat, int RadialProperty, int Dc, int CastingXp, string School, int[] Seeds, int[] Requires)
    {
        /// <summary>What PRC8's table (and so its script) says where the book says otherwise.</summary>
        public int ScriptDc { get; init; } = Dc;
        public int ScriptXp { get; init; } = CastingXp;
        /// <summary>d6 of backlash the book asks for and PRC8's script does not deal.</summary>
        public int Backlash { get; init; }
    }

    /// <summary>
    /// The ready-made spells whose numbers PRC8 changed, by epicspells.2da label: the book's Spellcraft DC, XP burnt at
    /// casting and missing backlash (SRD epic spells; a null keeps the table's value).
    /// </summary>
    static readonly Dictionary<string, (int? Dc, int? Xp, int Backlash)> Book = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DIREWIN"] = (319, 10000, 0), ["PESTIL"] = (104, 10000, 0), ["ET_FREE"] = (150, null, 0), ["RAINFIR"] = (50, 0, 0),
        ["GR_SP_RE"] = (45, null, 0), ["ANBLAST"] = (50, null, 0), ["ANBLIZZ"] = (78, null, 0), ["ENSLAVE"] = (80, 2000, 2),
        ["HELBALL"] = (90, 200, 0), ["NAILSKY"] = (62, null, 0), ["SP_WORM"] = (45, null, 0), ["MASSPEN"] = (55, null, 0),
        ["EP_RPLS"] = (52, null, 0), ["EP_SP_R"] = (68, 9500, 20), ["DRG_KNI"] = (38, null, 0), ["MORI"] = (86, null, 0),
        ["RUIN"] = (27, 2000, 0), ["GR_RUIN"] = (null, 2000, 0), ["MUMDUST"] = (null, 2000, 0),
    };

    /// <summary>The ready-made spells of the table that the book has; the rest are PRC8's own and are marked as such.</summary>
    static readonly HashSet<string> FromBook = new(StringComparer.OrdinalIgnoreCase)
    {
        "HELBALL", "RUIN", "GR_RUIN", "MORI", "ANBLAST", "ANBLIZZ", "MUMDUST", "MASSPEN", "EP_M_AR", "EP_SP_R", "NAILSKY", "PESTIL",
        "RAINFIR", "ET_FREE", "ENSLAVE", "EP_RPLS", "DIREWIN", "SP_WORM", "SUP_DIS", "DRG_KNI", "GR_SP_RE", "DREAMSC", "CON_RES",
    };

    public static bool InBook(World w, Spell s) => FromBook.Contains(w.Resources.TwoDA(Table).Get(s.Row, "LABEL"));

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
        var spell = new Spell(row, feat, t.GetInt(row, "ResFeatID", -1), t.GetInt(row, "SpellFeatIPID", -1), dc, t.GetInt(row, "CastingXP", 0),
            t.Get(row, "School"), Numbers("PrereqSeed", 5, 0), Numbers("Prereq", 4, 1));
        return Enabled(w) && Book.TryGetValue(t.Get(row, "LABEL"), out var b)
            ? spell with { Dc = b.Dc ?? spell.Dc, CastingXp = b.Xp ?? spell.CastingXp, Backlash = b.Backlash }
            : spell;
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
        // The book: spells with the heal or life seed ask for 24 ranks of Knowledge (religion or nature; Lore here).
        if (s.Seeds.Any(seed => seed is ForkEpicDesign.Heal or ForkEpicDesign.Life) && CreatureRules.SkillRankBase(c, 7) < ForkEpicDesign.KnowledgeForLife)
            return Error.Prerequisite;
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

    // ------------------------------------------------------------------ casting

    const int SkillSpellcraft = 16, MaxSkillBonus = 50, SpecialistBonus = 5, ProhibitedPenalty = 15;
    /// <summary>PRC8's epic spells are rows 4000-4076 of spells.2da; this one asks for no check of its own.</summary>
    const int FirstSpell = 4000, LastSpell = 4076;
    const string NoCheckScript = "ss_ep_reunited";

    /// <summary>The book counts an epic spell as 10th level (Concentration, anything that goes by spell level).</summary>
    public const int BookLevel = 10;

    public static bool IsEpic(World w, int spell) => spell is >= FirstSpell and <= LastSpell && Enabled(w);

    /// <summary>The DC PRC8's script asks of a save against a player's epic spell, without the spell focus it adds:
    /// the book's DC is 20 + the casting ability modifier.</summary>
    public static int SaveDc(World w, GameObject? caster, int spell, int dc) =>
        IsEpic(w, spell) && caster is Creature { IsPC: true } c ? dc - CreatureRules.EpicFocusAdded(w, c, spell) : dc;

    /// <summary>+5 for a specialist of the school, -15 for one who gave it up, else 0.</summary>
    public static int SchoolModifier(World w, Creature c, int school)
    {
        if (school <= 0) return 0;
        var schools = w.Resources.TwoDA("spellschools");
        if (c.Classes.Any(k => k.School > 0 && (ForkSchools.ChoseBarred(w, k) ? k.Barred.Contains(school) : schools.GetInt(k.School, "Opposition", -1) == school)))
            return -ProhibitedPenalty;
        return c.Classes.Any(k => k.School == school) ? SpecialistBonus : 0;
    }

    /// <summary>
    /// The book's check before PRC8's script. True: the cast is over (it fizzled and used the slot). False: the script is
    /// to run; where its own die could still fail a cast that passed here, Spellcraft is raised for that moment.
    /// Without a slot or the experience nothing is rolled: the script refuses with its own words.
    /// </summary>
    public static bool Judge(World w, Creature c, Spell s, int school, bool native = false)
    {
        if (!Knows(w, c, s)) return false;
        int left = c.Locals.Ints.GetValueOrDefault(ClassResources.EpicSlotsLocal), max = Math.Max(0, ClassResources.EpicSlotLimit(w, c));
        // Under the ability-score switch the limit is not known here (it reads 0): leave PRC8's count alone.
        if (left > max && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_PRIMARY_ABILITY_MODIFIER_RULE") == 0) Slots(c, left = max);
        if (left < 1) return false;
        if (w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_XP_COSTS") != 0 && s.CastingXp > 0
            && c.Experience - s.CastingXp < ItemCrafting.XpFloor(w, c)) return false;
        int ranks = Math.Max(0, CreatureRules.SkillRank(w, c, SkillSpellcraft)), bonus = ranks + SchoolModifier(w, c, school);
        int roll = !w.System<SkillSystem>().InCombat(c) && bonus + 10 >= s.Dc ? 10 : w.System<Combat.CombatSystem>().Dice.Roll(20);
        if (bonus + roll < s.Dc)
        {
            if (!ForkCheat.NoCost(c)) Slots(c, left - 1);
            w.Output?.SendMessage(c, $"The epic spell fizzles: Spellcraft {bonus + roll} against {s.Dc}.");
            return true;
        }
        w.Output?.SendMessage(c, $"The epic spell holds: Spellcraft {bonus + roll} against {s.Dc}.");
        if (native) return false;   // the engine acts the spell out and takes its cost itself (PayAndRun)
        // The script takes the table's experience and no backlash: make up the difference with the book here.
        if (s.CastingXp != s.ScriptXp && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_XP_COSTS") != 0)
            CreatureRules.SetXP(w, c, c.Experience - (s.CastingXp - s.ScriptXp));
        if (s.Backlash > 0 && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_BACKLASH_DAMAGE") != 0)
            HitPoints.Damage(w, c, c.Id, Enumerable.Range(0, s.Backlash).Sum(_ => w.System<Combat.CombatSystem>().Dice.Roll(6)), 8);
        // The script rolls again (a 1 at worst) against a DC no higher than this one.
        int lift = Math.Min(MaxSkillBonus, Math.Max(s.Dc, s.ScriptDc) - ranks - 1);
        if (lift > 0)
        {
            var k = Scripting.EffectConstants.Of(w);
            var e = new Scripting.Effect { Type = NwRules.EffectSkillIncrease, Creator = c.Id };
            e.Ints[0] = SkillSpellcraft;
            e.Ints[1] = lift;
            w.System<EffectSystem>().Apply(e, k.Temporary, c, 0.1f);
        }
        return false;
    }

    static void Slots(Creature c, int left)
    {
        c.Locals.Ints[ClassResources.EpicSlotsLocal] = left;
        c.Locals.Touch(ClassResources.EpicSlotsLocal);
    }

    [ModuleInitializer]
    internal static void Register() => ForkNativeSpells.Register(ForkSystems.EpicSpells, Gate,
        Enumerable.Range(FirstSpell, LastSpell - FirstSpell + 1).ToArray());

    static bool Gate(NativeSpell n)
    {
        if (n.Caster is not Creature { IsPC: true } c) return false;
        var w = n.World;
        string script = SpellTable.Get(w, n.SpellId, "ImpactScript");
        if (!script.StartsWith("ss_ep_", StringComparison.OrdinalIgnoreCase) || script.Equals(NoCheckScript, StringComparison.OrdinalIgnoreCase)) return false;
        var feats = w.Resources.TwoDA("feat");
        if (Spells(w).FirstOrDefault(s => feats.GetInt(s.Feat, "SPELLID", -1) == n.SpellId) is not { } spell) return false;
        int school = SpellTable.School(w, n.SpellId, c);
        string label = w.Resources.TwoDA(Table).Get(spell.Row, "LABEL");
        if (!Knows(w, c, spell)) return false;
        // Following the book: no stand-ins, the ritual's other casters, and any days of casting.
        bool strict = ForkEpicRitual.Strict(w);
        string? refused = strict && ForkEpicReadyMade.StandIn(label) ? StandInWords
            : ForkEpicReadyMade.Material(label) > c.Gold && !ForkCheat.NoCost(c) ? "You can't pay for the material component." : null;
        var seated = ForkEpicRitual.Gather(w, c, strict ? ForkEpicRitual.Book(label) : []);
        refused ??= seated == null ? "The ritual needs more casters close by, each with an unused slot to give." : null;
        // The engine's own acting out pays for itself, so it asks for the slot and the experience first.
        if (refused == null && ForkEpicReadyMade.Has(label))
            refused = c.Locals.Ints.GetValueOrDefault(ClassResources.EpicSlotsLocal) < 1 && !ForkCheat.NoCost(c) ? "You have no epic spell slot left."
                : spell.CastingXp > 0 && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_XP_COSTS") != 0 && !ForkCheat.NoCost(c)
                    && c.Experience - spell.CastingXp < ItemCrafting.XpFloor(w, c) ? "Casting it would cost you a level." : null;
        if (refused != null) { w.Output?.SendMessage(c, refused); return true; }
        bool native = ForkEpicReadyMade.Has(label), fizzled = Judge(w, c, spell, school, native);
        if (c.Locals.Ints.GetValueOrDefault(ClassResources.EpicSlotsLocal) > 0 || fizzled) ForkEpicRitual.Spend(w, seated!);
        if (strict && label.Equals("EP_SP_R", StringComparison.OrdinalIgnoreCase)
            && w.AllObjects.OfType<Creature>().Count(p => p is { IsPC: true, HasPlayer: true }) <= 1) w.Clock.AddHours(24 * 41);
        if (!native || fizzled) return fizzled;
        if (ForkEpicReadyMade.Material(label) is > 0 and var gold && !ForkCheat.NoCost(c)) w.Inventory.ChangeGold(c, -gold);
        PayAndRun(w, c, spell, label, n.Target, n.TargetLocation);
        return true;
    }

    /// <summary>For a spell the engine acts out: the slot, the book's experience and backlash, then the effect.</summary>
    internal static void PayAndRun(World w, Creature c, Spell s, string label, GameObject? target, Location at)
    {
        if (!ForkCheat.NoCost(c)) Slots(c, c.Locals.Ints.GetValueOrDefault(ClassResources.EpicSlotsLocal) - 1);
        if (s.CastingXp > 0 && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_XP_COSTS") != 0 && !ForkCheat.NoCost(c))
            CreatureRules.SetXP(w, c, c.Experience - s.CastingXp);
        int backlash = s.Backlash + ForkEpicReadyMade.OwnBacklash(label);
        if (backlash > 0 && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_BACKLASH_DAMAGE") != 0)
            HitPoints.Damage(w, c, c.Id, Enumerable.Range(0, backlash).Sum(_ => w.System<Combat.CombatSystem>().Dice.Roll(6)), 8);
        if (!c.IsDead) ForkEpicReadyMade.Run(w, c, label, target, at);
    }

    /// <summary>
    /// The book's casting time of the ready-made spells that take longer than a round, by spells.2da row (a minute: Animus
    /// Blizzard, Contingent Resurrection, Dire Winter, Dreamscape, Epic Mage Armor, Eternal Freedom, Greater Spell
    /// Resistance, Rain of Fire; ten minutes: Epic Repulsion, Pestilence; Ruin a full round). The time may be passed at once
    /// where that is safe. Spell Reflection's 41 days are not asked for.
    /// </summary>
    public static (float Seconds, bool Skip) BookCastTime(World w, int spell) => !Enabled(w) ? default : spell switch
    {
        4005 or 4011 or 4015 or 4017 or 4021 or 4025 or 4031 or 4054 => (60f, true),
        4022 or 4050 => (600f, true),
        4056 => (6f, false),
        _ => default,
    };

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
