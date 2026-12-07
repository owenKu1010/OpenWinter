using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Spellthief (a fork addition, Complete Adventurer p.13-20): sneak attack dice given up to steal spells, spell
/// effects, energy resistance, spell-like abilities and spell resistance; spells absorbed on a successful save; the
/// stolen spells cast later or burnt to fuel the class's own. Its abilities are feats a module adds (fixed ids below);
/// everything it holds is kept in creature locals (names below) so a panel can show it. Both rule sets have all
/// of it; only the action costs differ (the classic side has no swift actions to count).
/// </summary>
public static class ForkSpellthief
{
    // ------------------------------------------------------------------ ids (27870-27880, see 遷移/A9.md)
    public const int FeatStealSpell = 27870, FeatStealEffect = 27871, FeatStealResistance = 27872, FeatStealSla = 27873,
        FeatStealSr = 27874, FeatCastStolen = 27875, FeatAbsorb = 27876, FeatDetectMagic = 27877, FeatArcaneSight = 27878,
        FeatSpellgrace = 27879, FeatDiscover = 27880;

    public const string ClassLabel = "Spellthief";

    /// <summary>What the next sneak attack gives a die up for (<see cref="ModeLocal"/>).</summary>
    public const int ModeNone = 0, ModeSpell = 1, ModeEffect = 2, ModeResistance = 3, ModeSla = 4, ModeSr = 5;

    /// <summary>Sub-radial ids: a spell to name (steal spell / steal effect), an energy type, a held spell to cast, an option.</summary>
    public const int SubSpell = 0x10000000, SubEnergy = 0x20000000, SubStolen = 0x30000000, SubOption = 0x08000000;
    public const int OptionFuel = 1, OptionAbsorb = 2, OptionDrop = 3, OptionImmediate = 4;
    /// <summary>More sub-radial ids: a metamagic the named spell must have (a METAMAGIC_* bit, switched on and off), an entry of the spells seen, a held spell to give up.</summary>
    public const int SubMeta = 0x09000000, SubSeen = 0x0A000000, SubGiveUp = 0x0C000000;

    /// <summary>
    /// Creature locals. Options: <see cref="ModeLocal"/> (MODE_*), <see cref="WantLocal"/> (the spell named for steal
    /// spell / effect / spell-like ability, 0 or absent = random), <see cref="WantMetaLocal"/> (the metamagic it was
    /// prepared with, 0 = none), <see cref="EnergyLocal"/> (DAMAGE_TYPE_* flag, 0 = random), <see cref="FuelLocal"/> (1 =
    /// burn stolen energy before the class's own slots), <see cref="NoAbsorbLocal"/> (1 = don't absorb),
    /// <see cref="ImmediateLocal"/> (1 = from 20th level, use stolen energy as an immediate action). Held spells:
    /// <see cref="CountLocal"/> entries "OW_STH_{i}_ID/SPELL/LEVEL/SLEVEL/META/CL/DC/KIND/CLS" (ints; LEVEL is the level of
    /// the slot, SLEVEL the spell's own; KIND 0 spell, 1 spell-like ability; CLS the class it came from or -1), "_FROM"
    /// (object), "_END" (float, world time it is lost). <see cref="OverLocal"/> is 1 while more is held than the class
    /// level allows: the thief must give some up before stolen energy can be used.
    /// </summary>
    public const string ModeLocal = "OW_STH_MODE", WantLocal = "OW_STH_WANT", EnergyLocal = "OW_STH_ENERGY", FuelLocal = "OW_STH_FUEL",
        NoAbsorbLocal = "OW_STH_NOABSORB", CountLocal = "OW_STH_N", SerialLocal = "OW_STH_SERIAL",
        WantMetaLocal = "OW_STH_WANT_META", ImmediateLocal = "OW_STH_IMMEDIATE", OverLocal = "OW_STH_OVER", DetectEndLocal = "OW_STH_DETECT_END";

    /// <summary>The last stolen spell effect, energy resistance and spell resistance: what, from whom, until when (world time).</summary>
    public const string FxSpellLocal = "OW_STH_FX_SPELL", FxFromLocal = "OW_STH_FX_FROM", FxEndLocal = "OW_STH_FX_END",
        ResTypeLocal = "OW_STH_RES_TYPE", ResAmountLocal = "OW_STH_RES_AMOUNT", ResFromLocal = "OW_STH_RES_FROM", ResEndLocal = "OW_STH_RES_END",
        SrAmountLocal = "OW_STH_SR_AMOUNT", SrFromLocal = "OW_STH_SR_FROM", SrEndLocal = "OW_STH_SR_END",
        SightEndLocal = "OW_STH_SIGHT_END";

    /// <summary>On the victim, prefix + DAMAGE_TYPE_* flag + suffix: the resistance taken away and until when; and (prefix + spell id) a known spell that can't be cast until that time.</summary>
    public const string LossPrefix = "OW_STH_LOSS_", LossAmount = "_AMOUNT", LossEnd = "_END", LockPrefix = "OW_STH_LOCK_";

    /// <summary>Spells learnt of by Discover Spells: "OW_STH_SEEN_N", "OW_STH_SEEN_{i}" (spell ids) and "OW_STH_SEEN_{i}_META".</summary>
    public const string SeenCountLocal = "OW_STH_SEEN_N", SeenPrefix = "OW_STH_SEEN_";

    public const string EffectTag = "OW_STH_FX", ResistTag = "OW_STH_RES", SrTag = "OW_STH_SR", SightTag = "OW_STH_SIGHT";

    const int SightSpell = 20148, SkillConcentration = 1, SkillSpellcraft = 16, AssociateSummoned = 4;
    const float Touch = 2.5f, DetectRange = 18.288f, SightRange = 36.576f, Minute = 60f, Round = 6f;
    static readonly int[] Energies = { 16, 32, 128, 256, 2048 };   // DAMAGE_TYPE_ acid, cold, electrical, fire, sonic
    static readonly string[] EnergyNames = { "强酸", "寒冷", "电击", "火焰", "音波" };

    public sealed class Stolen
    {
        public int Id, Spell, Level, SpellLevel, Meta, CasterLevel, Dc, Kind, Class = -1;
        public uint From = GameObject.InvalidId;
        public double End;
    }

    // ------------------------------------------------------------------ basics

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static void Say(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }

    /// <summary>classes.2da row of the class (by label), -1 when the module hasn't got it.</summary>
    public static int Class(World w)
    {
        var t = w.Resources.TwoDA("classes");
        return (int)_classRows.GetValue(t, x =>
        {
            for (int i = 0; i < x.RowCount; i++)
                if (string.Equals(x.Get(i, "Label"), ClassLabel, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        });
    }

    /// <summary>Spellthief levels. A creature given the feats without the class (a test, a monster) counts its hit dice.</summary>
    public static int Level(World w, Creature c)
    {
        int cls = Class(w);
        int level = cls >= 0 ? CreatureRules.ClassLevel(c, cls) : 0;
        return level > 0 ? level : Has(w, c, FeatStealSpell) ? c.Classes.Sum(x => x.Level) : 0;
    }

    static int Cha(World w, Creature c) => CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha);

    /// <summary>The highest spell level steal spell (and absorb spell) reaches: 0-1 at 1st, 2nd at 4th, one more every two levels.</summary>
    public static int MaxStolenLevel(int level) => level < 4 ? 1 : Math.Min(9, level / 2);

    /// <summary>Energy resistance stolen: 10, 20 from 11th, 30 from 19th.</summary>
    public static int ResistanceAmount(int level) => level >= 19 ? 30 : level >= 11 ? 20 : 10;

    /// <summary>Spellgrace: +1 on saves against spells from 2nd level, +2 from 11th, +3 from 20th.</summary>
    public static int Spellgrace(World w, Creature c)
    {
        if (!Has(w, c, FeatSpellgrace)) return 0;
        int level = Level(w, c);
        return level >= 20 ? 3 : level >= 11 ? 2 : 1;
    }

    /// <summary>
    /// The class casts its own spells in light armour without arcane spell failure (shields and heavier armour count as
    /// usual), under both rule sets.
    /// </summary>
    public static bool IgnoresArmourFailure(World w, Creature c, int cls)
    {
        if (cls < 0 || cls != Class(w)) return false;
        if (!c.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return true;
        int ac = ForkMithral.LighterAC(w, armour, CreatureRules.ArmourItemAC(w, armour));
        return ac <= 3;   // cloth and the game's light armours (armor.2da rows 0-3: up to studded leather and hide)
    }

    static string SpellName(World w, int spell)
    {
        var t = SpellTable.Table(w);
        int strref = t.GetInt(spell, "Name", -1);
        string name = strref >= 0 ? w.Resources.TlkString((uint)strref) : "";
        return name.Length > 0 ? name : t.Get(spell, "Label");
    }

    static string Name(World w, GameObject o) => o.Name.Resolve(w.Resources.Talk);

    // ------------------------------------------------------------------ the held spells

    static string Key(int i, string field) => $"OW_STH_{i}_{field}";

    /// <summary>The stolen spells and spell-like abilities still held (those past their time are dropped).</summary>
    public static List<Stolen> Held(World w, Creature c)
    {
        var list = new List<Stolen>();
        int n = c.Locals.Ints.GetValueOrDefault(CountLocal);
        bool stale = false;
        for (int i = 0; i < n; i++)
        {
            var s = new Stolen
            {
                Id = c.Locals.Ints.GetValueOrDefault(Key(i, "ID")), Spell = c.Locals.Ints.GetValueOrDefault(Key(i, "SPELL")),
                Level = c.Locals.Ints.GetValueOrDefault(Key(i, "LEVEL")), Meta = c.Locals.Ints.GetValueOrDefault(Key(i, "META")),
                CasterLevel = c.Locals.Ints.GetValueOrDefault(Key(i, "CL")), Dc = c.Locals.Ints.GetValueOrDefault(Key(i, "DC")),
                Kind = c.Locals.Ints.GetValueOrDefault(Key(i, "KIND")), SpellLevel = c.Locals.Ints.GetValueOrDefault(Key(i, "SLEVEL")),
                Class = c.Locals.Ints.GetValueOrDefault(Key(i, "CLS"), -1), From = c.Locals.Objects.GetValueOrDefault(Key(i, "FROM"), GameObject.InvalidId),
                End = c.Locals.Floats.GetValueOrDefault(Key(i, "END")),
            };
            if (s.End > w.Time) list.Add(s); else stale = true;
        }
        if (stale) Store(w, c, list);
        return list;
    }

    static void Store(World w, Creature c, List<Stolen> list)
    {
        int old = c.Locals.Ints.GetValueOrDefault(CountLocal);
        for (int i = 0; i < Math.Max(old, list.Count); i++)
        {
            if (i >= list.Count)
            {
                foreach (var f in new[] { "ID", "SPELL", "LEVEL", "SLEVEL", "META", "CL", "DC", "KIND", "CLS" }) c.Locals.Ints.Remove(Key(i, f));
                c.Locals.Objects.Remove(Key(i, "FROM"));
                c.Locals.Floats.Remove(Key(i, "END"));
                continue;
            }
            var s = list[i];
            c.Locals.Ints[Key(i, "ID")] = s.Id; c.Locals.Ints[Key(i, "SPELL")] = s.Spell; c.Locals.Ints[Key(i, "LEVEL")] = s.Level;
            c.Locals.Ints[Key(i, "META")] = s.Meta; c.Locals.Ints[Key(i, "CL")] = s.CasterLevel; c.Locals.Ints[Key(i, "DC")] = s.Dc;
            c.Locals.Ints[Key(i, "SLEVEL")] = s.SpellLevel; c.Locals.Ints[Key(i, "CLS")] = s.Class;
            c.Locals.Ints[Key(i, "KIND")] = s.Kind; c.Locals.Objects[Key(i, "FROM")] = s.From; c.Locals.Floats[Key(i, "END")] = (float)s.End;
        }
        c.Locals.Ints[CountLocal] = list.Count;
        if (HalfLevels(list) > 2 * Level(w, c)) c.Locals.Ints[OverLocal] = 1; else c.Locals.Ints.Remove(OverLocal);
    }

    /// <summary>Half spell levels a held list counts for (a 0-level spell is half a level; spell-like abilities don't count).</summary>
    static int HalfLevels(IEnumerable<Stolen> list) => list.Where(s => s.Kind == 0).Sum(s => s.Level == 0 ? 1 : 2 * s.Level);

    /// <summary>More stolen spells are held than the class level allows (in spell levels).</summary>
    public static bool Over(World w, Creature c) => HalfLevels(Held(w, c)) > 2 * Level(w, c);

    /// <summary>
    /// Adds a stolen spell. The total held can't pass the class level in spell levels: a player then has to give up the
    /// ones it chooses before it can use any (<see cref="SubGiveUp"/>); any other creature loses the ones nearest their end.
    /// </summary>
    static Stolen Hold(World w, Creature c, Stolen s, Creature? from, double seconds)
    {
        var list = Held(w, c);
        s.Id = c.Locals.Ints[SerialLocal] = c.Locals.Ints.GetValueOrDefault(SerialLocal) + 1;
        s.CasterLevel = Math.Max(1, s.CasterLevel);
        s.From = from?.Id ?? GameObject.InvalidId;
        s.End = w.Time + seconds;
        list.Add(s);
        int cap = 2 * Level(w, c);
        if (!c.IsPC)
            while (HalfLevels(list) > cap && list.Where(x => x.Kind == 0 && x != s).OrderBy(x => x.End).FirstOrDefault() is { } oldest) list.Remove(oldest);
        Store(w, c, list);
        if (c.IsPC && HalfLevels(list) > cap) Say(w, c, "You hold more stolen spells than you can. Give some up before you use any.");
        return s;
    }

    /// <summary>Removes a held spell by its id (it was cast, burnt or dropped). Null when it is no longer held.</summary>
    public static Stolen? Take(World w, Creature c, int id)
    {
        var list = Held(w, c);
        var s = list.FirstOrDefault(x => x.Id == id);
        if (s == null) return null;
        list.Remove(s);
        Store(w, c, list);
        return s;
    }

    /// <summary>Puts back a held spell <see cref="Take"/> removed (the cast it paid for was interrupted before it was spent).</summary>
    public static void GiveBack(World w, Creature c, Stolen s)
    {
        if (s.End <= w.Time) return;
        var list = Held(w, c);
        list.Add(s);
        Store(w, c, list);
        if (s.Kind == 1 && Ability(w, s) is { } a) a.Lock();
    }

    /// <summary>How long a stolen spell is held: one hour of game time.</summary>
    static double HourSeconds(World w) => Math.Max(Minute, w.Clock.HourMs / 1000.0);

    // ------------------------------------------------------------------ the sneak attack

    /// <summary>
    /// A sneak attack about to be rolled with <paramref name="dice"/> sneak dice: the steal the attacker has chosen and
    /// the dice it costs (1, or 3 for spell resistance), or (0, 0). Nothing is given up when the attacker couldn't take
    /// anything anyway (no room left, the target's spell resistance already stolen).
    /// </summary>
    public static (int Mode, int Cost) Armed(World w, Creature attacker, GameObject target, int dice)
    {
        int mode = attacker.Locals.Ints.GetValueOrDefault(ModeLocal);
        if (mode == ModeNone || target is not Creature victim || victim == attacker) return (0, 0);
        int feat = ModeFeat(mode);
        if (feat < 0 || !Has(w, attacker, feat)) return (0, 0);
        int cost = mode == ModeSr ? 3 : 1;
        if (dice < cost) return (0, 0);
        if (mode == ModeSr && HoldsSr(w, attacker, victim)) return (0, 0);
        if (mode == ModeResistance && Energies.All(t => HoldsResistance(attacker, t))) return (0, 0);
        return (mode, cost);
    }

    static int ModeFeat(int mode) => mode switch
    {
        ModeSpell => FeatStealSpell, ModeEffect => FeatStealEffect, ModeResistance => FeatStealResistance,
        ModeSla => FeatStealSla, ModeSr => FeatStealSr, _ => -1,
    };

    static int FeatMode(int feat) => feat switch
    {
        FeatStealSpell => ModeSpell, FeatStealEffect => ModeEffect, FeatStealResistance => ModeResistance,
        FeatStealSla => ModeSla, FeatStealSr => ModeSr, _ => ModeNone,
    };

    public static bool IsSteal(int feat) => FeatMode(feat) != ModeNone;

    static readonly ConditionalWeakTable<OpenWinter.Aurora.Formats.TwoDA, object> _classRows = new();

    /// <summary>
    /// The rogue-type sneak dice of a creature (<paramref name="best"/> is the best feat it has of that chain). The
    /// Spellthief's own dice (one at 1st level and every four after) stack with those of its other classes.
    /// </summary>
    public static int SneakDice(World w, Creature c, int best)
    {
        if (c.Classes.Count < 2 || Class(w) is not (>= 0 and var mine) || CreatureRules.ClassLevel(c, mine) is not (> 0 and var level)) return best;
        var chain = CombatK.SneakAttackChains[0];
        int other = 0;
        foreach (var cls in c.Classes.Select(x => x.Class).Distinct().Where(x => x != mine))
        {
            int at = CreatureRules.ClassLevel(c, cls);
            var t = CreatureRules.ClassTable(w, cls, "FeatsTable");
            for (int i = 0; i < t.RowCount; i++)
                if (t.GetInt(i, "GrantedOnLevel", -1) is >= 1 and var granted && granted <= at)
                    other = Math.Max(other, Array.IndexOf(chain, t.GetInt(i, "FeatIndex", -1)) + 1);
        }
        return Math.Max(best, Math.Min(5, (level + 3) / 4) + other);
    }

    /// <summary>The sneak attack that gave dice up has hit: the steal happens.</summary>
    public static void OnSneakHit(World w, Creature attacker, Creature target, int mode)
    {
        bool done = mode switch
        {
            ModeSpell => StealSpell(w, attacker, target),
            ModeEffect => StealEffect(w, attacker, target),
            ModeResistance => StealResistance(w, attacker, target),
            ModeSla => StealSla(w, attacker, target),
            ModeSr => StealSr(w, attacker, target),
            _ => false,
        };
        if (!done) Say(w, attacker, "There was nothing to steal.");
    }

    // ------------------------------------------------------------------ steal spell

    /// <summary>The casting ability modifier a class's save DCs use.</summary>
    static int CastingModifier(World w, Creature c, int cls)
    {
        var classes = w.Resources.TwoDA("classes");
        int ability = NwRules.AbilityFromLabel(classes.Get(cls, "SpellcastingAbil"));
        if (ability < 0) ability = NwRules.AbilityFromLabel(classes.Get(cls, "PrimaryAbil"));
        return ability < 0 ? 0 : CreatureRules.AbilityModifier(w, c, ability);
    }

    static bool Locked(World w, Creature c, int spell) => c.Locals.Floats.GetValueOrDefault(LockPrefix + spell) > w.Time;

    /// <summary>A spontaneous caster whose spell was stolen can't cast that spell for a minute.</summary>
    public static bool KnownSpellLocked(World w, Creature c, int spell) => c.Locals.Floats.Count > 0 && Locked(w, c, spell);

    /// <summary>
    /// Steal Spell: a prepared spell, or a spell known together with a slot of its level (that spell is then barred for
    /// a minute), of a level the thief can reach; a spell prepared with metamagic counts as the level of its slot. The
    /// spell named is taken if the target has it (with exactly the metamagic named), else a random one. It is held for an
    /// hour with the target's caster level and save DC.
    /// </summary>
    public static bool StealSpell(World w, Creature thief, Creature target)
    {
        int max = MaxStolenLevel(Level(w, thief));
        var found = new List<(int Ci, int Level, int Index, int Spell, int Meta)>();
        for (int l = 0; l <= max; l++)
            foreach (var f in SpellsOf(w, target, l))
                if (f.Index < 0 || f.Ready) found.Add((f.Ci, l, f.Index, f.Spell, f.Meta));
        if (found.Count == 0) return false;
        int want = thief.Locals.Ints.GetValueOrDefault(WantLocal), wantMeta = thief.Locals.Ints.GetValueOrDefault(WantMetaLocal);
        var named = want > 0 ? found.Where(f => f.Spell == want && ForkMetaMagic.Base(f.Meta) == wantMeta).ToList() : new();
        var pick = named.Count > 0 ? named[0] : found[Random.Shared.Next(found.Count)];
        var from = target.Classes[pick.Ci];
        if (pick.Index >= 0) from.Memorized[pick.Level][pick.Index] = (pick.Spell, pick.Meta, false);
        else
        {
            target.SpellSlotsLeft[(pick.Ci, pick.Level)] = CreatureRules.SlotsLeft(w, target, pick.Ci, pick.Level) - 1;
            target.Locals.Floats[LockPrefix + pick.Spell] = (float)(w.Time + Minute);
        }
        int own = CreatureRules.SpellLevelFor(w, target, from.Class, pick.Spell);
        own = (own >= 0 ? own : pick.Level) + ForkMetaMagic.HeightenBy(pick.Meta);
        w.MarkChanged(target);
        Hold(w, thief, new Stolen
        {
            Spell = pick.Spell, Level = pick.Level, SpellLevel = own, Meta = pick.Meta, Class = from.Class,
            CasterLevel = SpellSlots.ClassCasterLevel(w, target, from.Class),
            Dc = 10 + own + CastingModifier(w, target, from.Class) + CreatureRules.SpellFocusBonus(w, target, pick.Spell),
        }, target, HourSeconds(w));
        Say(w, thief, $"从{Name(w, target)}身上窃得法术：{SpellName(w, pick.Spell, pick.Meta)}（{pick.Level} 环）。");
        Say(w, target, $"{Name(w, thief)}窃走了你的法术：{SpellName(w, pick.Spell, pick.Meta)}。");
        if (Has(w, thief, FeatDiscover)) Discover(w, thief, target, pick.Level);
        return true;
    }

    /// <summary>The spells a creature has ready at a slot level: prepared ones (Index in the list), and known ones while a slot is left (Index -1).</summary>
    static IEnumerable<(int Ci, int Index, int Spell, int Meta, bool Ready)> SpellsOf(World w, Creature c, int level)
    {
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            if (CreatureRules.MemorizesSpells(w, cc.Class))
            {
                for (int i = 0; i < cc.Memorized[level].Count; i++)
                    if (cc.Memorized[level][i] is { Ready: true, Spell: >= 0 } m) yield return (ci, i, m.Spell, m.Meta, true);
            }
            else if (CreatureRules.SlotsLeft(w, c, ci, level) > 0)
                foreach (int spell in cc.KnownSpells[level])
                    if (!Locked(w, c, spell)) yield return (ci, -1, spell, NwRules.MetaNone, true);
        }
    }

    /// <summary>Discover Spells: the thief learns every spell of that level the target has prepared or knows.</summary>
    static void Discover(World w, Creature thief, Creature target, int level)
    {
        var spells = new List<(int Spell, int Meta)>();
        foreach (var cc in target.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            if (CreatureRules.MemorizesSpells(w, cc.Class)) spells.AddRange(cc.Memorized[level].Where(m => m.Ready && m.Spell >= 0).Select(m => (m.Spell, m.Meta)));
            else spells.AddRange(cc.KnownSpells[level].Select(s => (s, NwRules.MetaNone)));
        }
        spells = spells.Distinct().ToList();
        if (spells.Count == 0) return;
        var seen = SeenSpells(thief);
        foreach (var s in spells)
        {
            if (seen.Contains(s)) continue;
            thief.Locals.Ints[SeenPrefix + seen.Count] = s.Spell;
            thief.Locals.Ints[SeenPrefix + seen.Count + "_META"] = s.Meta;
            seen.Add(s);
        }
        thief.Locals.Ints[SeenCountLocal] = seen.Count;
        Say(w, thief, $"法术明晰：{Name(w, target)}的 {level} 环法术有 " + string.Join("、", spells.Select(s => SpellName(w, s.Spell, s.Meta))) + "。");
    }

    /// <summary>The spells Discover Spells has shown the thief, with the metamagic they were prepared with.</summary>
    static List<(int Spell, int Meta)> SeenSpells(Creature c)
    {
        var list = new List<(int, int)>();
        int n = c.Locals.Ints.GetValueOrDefault(SeenCountLocal);
        for (int i = 0; i < n; i++) list.Add((c.Locals.Ints.GetValueOrDefault(SeenPrefix + i), c.Locals.Ints.GetValueOrDefault(SeenPrefix + i + "_META")));
        return list;
    }

    /// <summary>The spells Discover Spells has shown the thief (offered when naming a spell to steal).</summary>
    public static List<int> Seen(Creature c) => SeenSpells(c).Select(s => s.Spell).Distinct().ToList();

    static string SpellName(World w, int spell, int meta)
    {
        string name = SpellName(w, spell);
        return ForkMetaMagic.Base(meta) == 0 ? name : $"{name}（{Requests.SpellbookRequests.MetaName(w, meta)}）";
    }

    // ------------------------------------------------------------------ steal spell effect

    /// <summary>A creature a spell can never affect, by the kind of creature it is for (Enlarge Person, Hold Animal, Charm Person...).</summary>
    static bool CannotAffect(World w, Creature c, int spell)
    {
        string label = SpellTable.Table(w).Get(spell, "Label").Replace("_", "");
        bool Says(string s) => label.Contains(s, StringComparison.OrdinalIgnoreCase);
        bool Race(params int[] any) => any.Any(c.IsRace);
        bool humanoid = Race(0, 1, 2, 3, 4, 5, 6, 12, 13, 14, 15);
        if (Says("EnlargePerson") || Says("ReducePerson") || Says("EnlargePeople") || Says("CharmPerson") || Says("HoldPerson") || Says("DominatePerson")) return !humanoid;
        if (Says("AnimalGrowth") || Says("HoldAnimal") || Says("DominateAnimal") || Says("CharmAnimal") || Says("CalmAnimal")) return !Race(8, 9);
        if (Says("ControlUndead") || Says("CommandUndead") || Says("HaltUndead")) return !Race(24);
        if (Says("DominateVermin") || Says("GiantVermin")) return !Race(25);
        return false;
    }

    /// <summary>
    /// Steal Spell Effect: one spell on the target (one Dispel Magic could end, its caster level no more than class level +
    /// Charisma modifier) moves to the thief for a minute per class level; whatever time is left after that goes back to
    /// the target. A spell that can't affect the thief is only suppressed on the target for that long.
    /// </summary>
    public static bool StealEffect(World w, Creature thief, Creature target)
    {
        var k = EffectConstants.Of(w);
        int level = Level(w, thief), limit = level + Cha(w, thief);
        int curse = k["EFFECT_TYPE_CURSE"];
        var groups = Stealable(w, target).Where(g => g.Max(e => e.CasterLevel) <= limit && g.All(e => e.Type != curse)).ToList();
        if (groups.Count == 0) return false;
        int want = thief.Locals.Ints.GetValueOrDefault(WantLocal);
        var pick = groups.FirstOrDefault(g => g.Key == want && want > 0) ?? groups[Random.Shared.Next(groups.Count)];
        var effects = w.System<EffectSystem>();
        double mine = level * Minute, shown = 0;
        var taken = pick.ToList();
        bool useless = CannotAffect(w, thief, pick.Key);
        bool anyLeft = false, gained = false;
        var later = new List<(Effect Back, bool Permanent, double Left, bool Held)>();
        foreach (var e in taken)
        {
            bool permanent = e.DurationType == k.Permanent;
            double left = permanent ? double.MaxValue : e.ExpiresAt - w.Time;
            if (left <= 0) continue;
            shown = Math.Max(shown, Math.Min(left, mine));
            bool held = !useless && !EffectImmunity.Blocks(w, thief, e);
            if (held)
            {
                var copy = e.Copy(); copy.Tag = EffectTag;
                effects.Apply(copy, k.Temporary, thief, (float)Math.Min(left, mine));
                gained = true;
            }
            if (left > mine) { anyLeft = true; later.Add((e.Copy(), permanent, permanent ? 0 : left - mine, held)); }
        }
        effects.RemoveWhere(target, e => taken.Contains(e));
        if (later.Count > 0)
        {
            uint id = target.Id, by = thief.Id;
            int spell = pick.Key;
            // What the thief couldn't hold to the end returns to its owner, unless it was ended (dispelled) on the thief.
            bool still = true;
            w.After(Math.Max(0, mine - 0.1), () => still = w.Get(by) is not Creature holder || holder.IsDead || holder.Effects.Any(e => e.Tag == EffectTag && e.SpellId == spell));
            w.After(mine, () =>
            {
                if (w.Get(id) is not Creature owner || owner.IsDestroyed || owner.IsDead) return;
                foreach (var x in later)
                    if (still || !x.Held) effects.Apply(x.Back, x.Permanent ? k.Permanent : k.Temporary, owner, (float)x.Left);
            });
        }
        thief.Locals.Ints[FxSpellLocal] = pick.Key;
        thief.Locals.Objects[FxFromLocal] = target.Id;
        thief.Locals.Floats[FxEndLocal] = (float)(w.Time + shown);
        Say(w, thief, (gained ? $"从{Name(w, target)}身上窃得法术效果：" : $"压制了{Name(w, target)}身上的法术效果（对你无效）：")
            + SpellName(w, pick.Key) + (anyLeft ? "（时间到后归还）。" : "。"));
        Say(w, target, $"{Name(w, thief)}窃走了你身上的法术效果：{SpellName(w, pick.Key)}。");
        return true;
    }

    /// <summary>The spells running on a creature that Dispel Magic could end.</summary>
    static IEnumerable<IGrouping<int, Effect>> Stealable(World w, Creature target)
    {
        var k = EffectConstants.Of(w);
        return target.Effects.Where(e => !e.Hidden && e.SubType == k.Magical && e.SpellId >= 0 && e.DurationType != k.Instant && e.Tag != EffectTag
                && e.Tag != SightTag && (e.SpellId >= SpellTable.Table(w).RowCount || SpellTable.UserType(w, e.SpellId) == 1)).GroupBy(e => e.SpellId);
    }

    // ------------------------------------------------------------------ steal energy resistance

    /// <summary>The target's resistance to one energy type from items, feats and effects (before any loss to a thief).</summary>
    static int ResistanceOf(World w, Creature c, int type)
    {
        var k = EffectConstants.Of(w);
        int best = ItemPropertyRules.ItemDamageResistance(w, c, type);
        foreach (var e in c.Effects)
            if (e.Type == k.DamageResistance && (e.Ints[0] & type) != 0 && e.Tag != ResistTag) best = Math.Max(best, e.Ints[1]);
        return best;
    }

    static bool ImmuneTo(World w, Creature c, int type)
    {
        var k = EffectConstants.Of(w);
        int pct = ItemPropertyRules.ItemDamageImmunity(w, c, type);
        foreach (var e in c.Effects)
            if (e.Type == k.DamageImmunityIncrease && (e.Ints[0] & type) != 0) pct += e.Ints[1];
        return pct >= 100;
    }

    static bool HoldsResistance(Creature thief, int type) => thief.Effects.Any(e => e.Tag == ResistTag && e.Ints[0] == type);

    /// <summary>
    /// When the target's resistance to a type comes from something temporary, how long that lasts still; infinite when
    /// it doesn't. 0 when it has none (left).
    /// </summary>
    static double ResistanceLeft(World w, Creature c, int type)
    {
        var k = EffectConstants.Of(w);
        double left = ItemPropertyRules.ItemDamageResistance(w, c, type) > 0 || ItemPropertyRules.ItemDamageImmunity(w, c, type) > 0 ? double.PositiveInfinity : 0;
        foreach (var e in c.Effects)
            if (e.Type == k.DamageResistance && (e.Ints[0] & type) != 0 && e.Tag != ResistTag || e.Type == k.DamageImmunityIncrease && (e.Ints[0] & type) != 0)
                left = Math.Max(left, e.DurationType == k.Temporary ? e.ExpiresAt - w.Time : double.PositiveInfinity);
        return left;
    }

    /// <summary>
    /// Steal Energy Resistance: resistance 10 (20 from 11th level, 30 from 19th) to an energy type the target resists or
    /// is immune to, for a minute (or until the spell that gives it to the target ends); the target's resistance drops by
    /// as much (an immunity stays as it is). The type named, else a random one; never one the thief holds already.
    /// </summary>
    public static bool StealResistance(World w, Creature thief, Creature target)
    {
        int want = thief.Locals.Ints.GetValueOrDefault(EnergyLocal);
        var has = Energies.Where(t => !HoldsResistance(thief, t) && (ImmuneTo(w, target, t) || ResistanceOf(w, target, t) > 0)).ToList();
        if (has.Count == 0) return false;
        int type = has.Contains(want) ? want : has[Random.Shared.Next(has.Count)];
        bool immune = ImmuneTo(w, target, type);
        int amount = ResistanceAmount(Level(w, thief));
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        double source = ResistanceLeft(w, target, type);
        float seconds = (float)Math.Min(Minute, source);
        var gain = new Effect { Type = k.DamageResistance, SubType = k.Supernatural, Creator = thief.Id, Tag = ResistTag };
        gain.Ints[0] = type; gain.Ints[1] = amount; gain.Ints[2] = 0;
        effects.Apply(gain, k.Temporary, thief, seconds);
        string amountKey = LossPrefix + type + LossAmount, endKey = LossPrefix + type + LossEnd;
        if (!immune)
        {
            target.Locals.Ints[amountKey] = amount;
            target.Locals.Floats[endKey] = (float)(w.Time + seconds);
        }
        thief.Locals.Ints[ResTypeLocal] = type;
        thief.Locals.Ints[ResAmountLocal] = amount;
        thief.Locals.Objects[ResFromLocal] = target.Id;
        thief.Locals.Floats[ResEndLocal] = (float)(w.Time + seconds);
        if (!double.IsPositiveInfinity(source))
        {
            // A temporary resistance (a spell's) that ends early takes the stolen one with it.
            double end = w.Time + seconds;
            uint id = target.Id, by = thief.Id;
            void Watch()
            {
                if (w.Time >= end || w.Get(by) is not Creature holder || !HoldsResistance(holder, type)) return;
                if (w.Get(id) is Creature { IsDead: false } owner && ResistanceLeft(w, owner, type) <= 0)
                {
                    effects.RemoveWhere(holder, e => e.Tag == ResistTag && e.Ints[0] == type);
                    owner.Locals.Floats.Remove(endKey);
                    owner.Locals.Ints.Remove(amountKey);
                    return;
                }
                w.After(1, Watch);
            }
            w.After(1, Watch);
        }
        string energy = EnergyNames[Array.IndexOf(Energies, type)];
        Say(w, thief, $"从{Name(w, target)}身上窃得{energy}抗力 {amount}。");
        Say(w, target, $"{Name(w, thief)}窃走了你的{energy}抗力 {amount}。");
        return true;
    }

    /// <summary>The energy resistance thieves have taken from this creature (asked when damage of that type is resisted).</summary>
    public static int ResistanceLoss(World w, GameObject target, int type)
    {
        if (target.Locals.Floats.Count == 0 || Array.IndexOf(Energies, type) < 0) return 0;
        return target.Locals.Floats.GetValueOrDefault(LossPrefix + type + LossEnd) > w.Time ? target.Locals.Ints.GetValueOrDefault(LossPrefix + type + LossAmount) : 0;
    }

    // ------------------------------------------------------------------ steal spell-like ability

    /// <summary>A stolen spell-like ability: its owner can't use it at all until the thief has used it or its minute is over; the use taken is spent only if the thief used it.</summary>
    sealed class LockedAbility
    {
        public required World World;
        public required Creature Owner;
        public required uint Thief;
        public required int HeldId;
        /// <summary>The creature's spell abilities of that spell (the first is the use taken), or the feat and its uses left.</summary>
        public List<SpellAbility> Uses = new();
        public int Feat = -1, FeatUses;
        bool _locked;

        public void Lock()
        {
            if (_locked) return;
            _locked = true;
            foreach (var u in Uses) u.Ready = false;
            if (Feat >= 0) CreatureRules.AdjustFeatUses(World, Owner, Feat, -FeatUses);
            World.MarkChanged(Owner);
        }

        public void Unlock(bool used)
        {
            if (!_locked) return;
            _locked = false;
            foreach (var u in Uses.Skip(used ? 1 : 0)) u.Ready = true;
            if (Feat >= 0 && FeatUses - (used ? 1 : 0) is > 0 and var back) CreatureRules.AdjustFeatUses(World, Owner, Feat, back);
            World.MarkChanged(Owner);
        }
    }

    static readonly ConditionalWeakTable<World, List<LockedAbility>> _abilities = new();

    static LockedAbility? Ability(World w, Stolen s) =>
        _abilities.TryGetValue(w, out var list) ? list.FirstOrDefault(a => a.HeldId == s.Id && a.Owner.Id == s.From) : null;

    /// <summary>The thief has used a stolen spell-like ability: its owner has the rest of its uses back.</summary>
    public static void AbilityUsed(World w, Creature thief, Stolen s)
    {
        if (s.Kind == 1 && Ability(w, s) is { } a && a.Thief == thief.Id) a.Unlock(used: true);
    }

    static readonly ConditionalWeakTable<OpenWinter.Aurora.Formats.TwoDA, Dictionary<string, int>> _scripts = new();

    /// <summary>The spell a feat's spells.2da row gives as a spell-like ability (the same impact script as a real spell), or -1.</summary>
    static int AbilitySpell(World w, int feat)
    {
        int spell = w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1);
        if (spell < 0 || !SpellTable.Exists(w, spell) || SpellTable.UserType(w, spell) == 1) return spell >= 0 && SpellTable.Exists(w, spell) ? spell : -1;
        var t = SpellTable.Table(w);
        var scripts = _scripts.GetValue(t, x =>
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < x.RowCount; i++)
                if (x.GetInt(i, "UserType", 0) == 1 && x.Get(i, "ImpactScript") is { Length: > 0 } s && s != "****") d.TryAdd(s, i);
            return d;
        });
        return t.Get(spell, "ImpactScript") is { Length: > 0 } own && scripts.TryGetValue(own, out int real) ? real : -1;
    }

    /// <summary>The spell-like abilities of a creature with a use left: (spell, caster level, feat or -1).</summary>
    static List<(int Spell, int CasterLevel, int Feat)> AbilitiesOf(World w, Creature c)
    {
        var list = new List<(int, int, int)>();
        foreach (var a in c.SpellAbilities)
            if (a.Ready && SpellTable.Exists(w, a.Spell) && SpellTable.UserType(w, a.Spell) == 1 && !Unusable(w, c, a.Spell) && list.All(x => x.Item1 != a.Spell))
                list.Add((a.Spell, a.CasterLevel, -1));
        foreach (int feat in c.Feats.Distinct())
        {
            if (IsAbility(feat) || CreatureRules.MaxFeatUses(w, c, feat) <= 0 || CreatureRules.RemainingFeatUses(w, c, feat) is <= 0 or int.MaxValue) continue;
            int spell = AbilitySpell(w, feat);
            if (spell >= 0 && !Unusable(w, c, spell) && list.All(x => x.Item1 != spell)) list.Add((spell, Math.Max(1, c.TotalLevel), feat));
        }
        return list;
    }

    /// <summary>An ability its owner can't use itself can't be stolen: a summoned creature summons nothing.</summary>
    static bool Unusable(World w, Creature c, int spell) =>
        c.AssociateType == AssociateSummoned && c.Master != GameObject.InvalidId
        && SpellTable.Table(w).Get(spell, "Label") is var label && (label.Contains("Summon", StringComparison.OrdinalIgnoreCase) || label.Contains("Gate", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Steal Spell-Like Ability: one use of a spell-like ability the target could use, of a level up to a third of the
    /// class level. The thief may use it once within a minute, at the target's caster level; the target can't use that
    /// ability until the thief has, or the minute is over (an unused one goes back).
    /// </summary>
    public static bool StealSla(World w, Creature thief, Creature target)
    {
        int max = Level(w, thief) / 3;
        var found = AbilitiesOf(w, target).Where(a => SpellTable.Innate(w, a.Spell) <= max).ToList();
        if (found.Count == 0) return false;
        int want = thief.Locals.Ints.GetValueOrDefault(WantLocal);
        int at = want > 0 ? found.FindIndex(a => a.Spell == want) : -1;
        var pick = found[at >= 0 ? at : Random.Shared.Next(found.Count)];
        int innate = SpellTable.Innate(w, pick.Spell);
        var held = Hold(w, thief, new Stolen
        {
            Spell = pick.Spell, Level = innate, SpellLevel = innate, Meta = NwRules.MetaNone, CasterLevel = pick.CasterLevel, Kind = 1,
            Dc = 10 + innate + Cha(w, target),
        }, target, Minute);
        var locked = new LockedAbility { World = w, Owner = target, Thief = thief.Id, HeldId = held.Id, Feat = pick.Feat };
        if (pick.Feat >= 0) locked.FeatUses = CreatureRules.RemainingFeatUses(w, target, pick.Feat);
        else locked.Uses.AddRange(target.SpellAbilities.Where(a => a.Spell == pick.Spell && a.Ready));
        locked.Lock();
        _abilities.GetOrCreateValue(w).Add(locked);
        w.After(Minute, () => { locked.Unlock(used: false); if (_abilities.TryGetValue(w, out var all)) all.Remove(locked); });
        Say(w, thief, $"从{Name(w, target)}身上窃得类法术能力：{SpellName(w, pick.Spell)}（一分钟内可用一次）。");
        Say(w, target, $"{Name(w, thief)}窃走了你的类法术能力：{SpellName(w, pick.Spell)}。");
        return true;
    }

    // ------------------------------------------------------------------ steal spell resistance

    static bool HoldsSr(World w, Creature thief, Creature target) => target.Effects.Any(e => e.Tag == SrTag && e.Creator == thief.Id);

    /// <summary>How long the target's spell resistance lasts still: infinite unless it comes from a temporary effect; 0 when it has none.</summary>
    static double SrLeft(World w, Creature c)
    {
        var k = EffectConstants.Of(w);
        var temporary = c.Effects.Where(e => e.Type == NwRules.EffectSpellResistanceIncrease && e.DurationType == k.Temporary && ForkDescriptorResistance.Limit(e) == 0).ToList();
        if (temporary.Count == 0) return c.Effects.Any(e => e.Type == NwRules.EffectSpellResistanceIncrease) || CreatureRules.SpellResistance(w, c) > 0 ? double.PositiveInfinity : 0;
        // Compared with what it would have without them.
        int with = CreatureRules.SpellResistance(w, c), best = temporary.Max(e => e.Ints[0]);
        var all = c.Effects.ToList();
        foreach (var e in temporary) c.Effects.Remove(e);
        int without = CreatureRules.SpellResistance(w, c);
        c.Effects.Clear();
        c.Effects.AddRange(all);
        return without >= with && with > 0 ? double.PositiveInfinity : temporary.Where(e => e.Ints[0] == best).Max(e => e.ExpiresAt) - w.Time;
    }

    /// <summary>
    /// Steal Spell Resistance (three sneak dice): the target's spell resistance drops by 5 and the thief gains spell
    /// resistance 5 + class level, no more than the target had, for Charisma modifier rounds (at least one). Not again on
    /// the same target until it is over; spell resistance the target has from something temporary ends with that.
    /// </summary>
    public static bool StealSr(World w, Creature thief, Creature target)
    {
        int had = CreatureRules.SpellResistance(w, target);
        if (had <= 0 || HoldsSr(w, thief, target)) return false;
        int amount = Math.Min(5 + Level(w, thief), had);
        double source = SrLeft(w, target);
        float seconds = (float)Math.Min(Math.Max(1, Cha(w, thief)) * Round, source);
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        var loss = new Effect { Type = NwRules.EffectSpellResistanceDecrease, SubType = k.Supernatural, Creator = thief.Id, Tag = SrTag };
        loss.Ints[0] = 5;
        effects.Apply(loss, k.Temporary, target, seconds);
        effects.RemoveWhere(thief, e => e.Tag == SrTag && e.Creator == thief.Id && e.Type == NwRules.EffectSpellResistanceIncrease);
        var gain = new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = k.Supernatural, Creator = thief.Id, Tag = SrTag };
        gain.Ints[0] = amount;
        effects.Apply(gain, k.Temporary, thief, seconds);
        thief.Locals.Ints[SrAmountLocal] = amount;
        thief.Locals.Objects[SrFromLocal] = target.Id;
        thief.Locals.Floats[SrEndLocal] = (float)(w.Time + seconds);
        if (!double.IsPositiveInfinity(source))
        {
            double end = w.Time + seconds;
            uint id = target.Id, by = thief.Id;
            void Watch()
            {
                if (w.Time >= end || w.Get(by) is not Creature holder || w.Get(id) is not Creature owner || !HoldsSr(w, holder, owner)) return;
                if (!owner.IsDead && SrLeft(w, owner) <= 0)
                {
                    effects.RemoveWhere(holder, e => e.Tag == SrTag && e.Creator == by && e.Type == NwRules.EffectSpellResistanceIncrease);
                    effects.RemoveWhere(owner, e => e.Tag == SrTag && e.Creator == by);
                    return;
                }
                w.After(1, Watch);
            }
            w.After(1, Watch);
        }
        Say(w, thief, $"从{Name(w, target)}身上窃得法术抗力 {amount}。");
        Say(w, target, $"{Name(w, thief)}窃走了你的部分法术抗力。");
        return true;
    }

    // ------------------------------------------------------------------ absorb spell

    /// <summary>An effect of a spell this creature absorbed: it has none on it.</summary>
    public static bool Absorbed(GameObject target, Effect e) => e.SpellCast?.AbsorbedBy is { } by && by.Contains(target.Id);

    /// <summary>
    /// Absorb Spell: the thief has just saved against a spell aimed at it (not an area spell). A level check (d20 + class
    /// level against 10 + the spell's caster level) leaves the spell without any effect on it and holds it as a stolen
    /// spell; when the check fails the spell works as usual. True when absorbed.
    /// </summary>
    public static bool Absorb(World w, Creature thief, GameObject? versus, int spell, SpellCastInfo? cast = null)
    {
        if (versus is not Creature caster || caster == thief || !Has(w, thief, FeatAbsorb)) return false;
        if (thief.Locals.Ints.GetValueOrDefault(NoAbsorbLocal) != 0) return false;
        cast ??= caster.LastSpell;
        if (cast == null || cast.Target != thief.Id || spell >= 0 && cast.SpellId != spell) return false;
        if (cast.AbsorbedBy?.Contains(thief.Id) == true) return true;
        int id = cast.SpellId;
        // Spells only (from a slot, stolen, or from an item): spell-like abilities and feats aren't spells to take.
        bool item = cast.CastItem != GameObject.InvalidId;
        if (cast.FeatId >= 0 || !item && cast.StolenClass < 0 && (cast.ClassType < 0 || cast.ClassType == NwRules.ClassInvalid)) return false;
        if (SpellTable.UserType(w, id) != 1 || SpellTable.Get(w, id, "TargetShape") is { Length: > 0 } shape && shape != "****") return false;
        int own = cast.SpellLevel >= 0 ? cast.SpellLevel : SpellTable.Innate(w, id), slot = cast.SlotLevel >= 0 ? cast.SlotLevel : own;
        int level = Level(w, thief);
        if (slot > MaxStolenLevel(level)) return false;
        int roll = Random.Shared.Next(1, 21);
        bool ok = roll + level >= 10 + cast.CasterLevel;
        Say(w, thief, $"吸收法术：{roll} + {level} = {roll + level}，对抗 DC {10 + cast.CasterLevel}：" + (ok ? "成功" : "失败") + "。");
        if (!ok) return false;
        (cast.AbsorbedBy ??= new()).Add(thief.Id);
        int cls = cast.StolenClass >= 0 ? cast.StolenClass : item || cast.ClassType == NwRules.ClassInvalid ? -1 : cast.ClassType;
        int dc = cast.SaveDC > 0 ? cast.SaveDC : 10 + own + (cls >= 0 ? CastingModifier(w, caster, cls) : 0) + CreatureRules.SpellFocusBonus(w, caster, id);
        Hold(w, thief, new Stolen { Spell = id, Level = slot, SpellLevel = own, Meta = cast.MetaMagic, CasterLevel = cast.CasterLevel, Dc = dc, Class = cls }, caster, HourSeconds(w));
        Say(w, thief, $"吸收了{Name(w, caster)}的法术：{SpellName(w, id, cast.MetaMagic)}（{slot} 环）。");
        return true;
    }

    // ------------------------------------------------------------------ stolen energy for the class's own spells

    /// <summary>
    /// The held spell whose energy pays for one of the class's own spells of <paramref name="slotLevel"/>: the lowest
    /// that is high enough. Asked when the class is out of slots of that level, or first when the thief prefers it.
    /// </summary>
    public static Stolen? Fuel(World w, Creature c, int cls, int slotLevel, bool outOfSlots)
    {
        if (c.Locals.Ints.GetValueOrDefault(CountLocal) == 0 || cls != Class(w) || Level(w, c) < 4) return null;
        if (!outOfSlots && c.Locals.Ints.GetValueOrDefault(FuelLocal) == 0) return null;
        if (Over(w, c)) return null;   // some must be given up first
        return Held(w, c).Where(s => s.Kind == 0 && s.Level >= slotLevel).OrderBy(s => s.Level).ThenBy(s => s.End).FirstOrDefault();
    }

    /// <summary>From 20th level, on: stolen energy is used as an immediate action.</summary>
    static bool Immediate(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(ImmediateLocal) != 0 && Level(w, c) >= 20;

    /// <summary>Whether one of the thief's own spells would be paid for with stolen energy as an immediate action; the cast is then set up for that.</summary>
    public static bool PaysImmediately(World w, Creature c, CastSpellAction cast)
    {
        if (!Immediate(w, c)) return false;
        if (SpellSlots.Find(w, c, cast.Spell, cast.MetaMagic, cast.Class, cast.DomainLevel, cast.Spontaneous, anyMetaInClass: cast.FromPlayer)?.Stolen == null) return false;
        return cast.Instant = cast.Immediate = true;
    }

    /// <summary>Casts at once, in the middle of whatever the creature is doing (an immediate action).</summary>
    public static bool CastNow(World w, Creature c, CastSpellAction cast)
    {
        if (!c.Commandable || !cast.Queued(w, c)) return false;
        var status = ActionStatus.InProgress;
        for (int i = 0; i < 20 && status == ActionStatus.InProgress; i++) status = cast.Step(w, c, 0.05f);
        if (status == ActionStatus.InProgress) cast.Cancel(w, c);
        if (status == ActionStatus.Failed) return false;
        TurnEconomy.Note(w, c, TurnEconomy.Immediate);
        return true;
    }

    // ------------------------------------------------------------------ detect magic, arcane sight

    /// <summary>A magical aura on a thing: what it comes from, how strong, its school (0 unknown) and the Spellcraft DC to tell that school; a dim one lingers after its spell has ended.</summary>
    sealed record Aura(string What, int Strength, int School, int Dc, bool Dim = false);

    static readonly string[] StrengthNames = { "微弱", "中等", "强烈", "压倒性" };
    static readonly string[] SchoolNames = { "通用", "防护", "咒法", "预言", "惑控", "塑能", "幻术", "死灵", "变化" };

    static int SpellStrength(int level) => level <= 3 ? 0 : level <= 6 ? 1 : level <= 9 ? 2 : 3;
    static int ItemStrength(int casterLevel) => casterLevel <= 5 ? 0 : casterLevel <= 11 ? 1 : casterLevel <= 20 ? 2 : 3;

    /// <summary>A magic item's caster level: that of the spells it casts, else three times its enhancement, else the least.</summary>
    static int ItemCasterLevel(World w, Item item)
    {
        int best = 1;
        foreach (var p in item.Properties)
            best = Math.Max(best, p.Type switch
            {
                15 => w.Resources.TwoDA("iprp_spells").GetInt(p.SubType, "CasterLvl", 1),      // cast spell
                1 or 6 or 56 => 3 * CreatureRules.PropertyValue(w, p),                          // armour class, enhancement, attack
                _ => 3,
            });
        return best;
    }

    static readonly ConditionalWeakTable<GameObject, List<(int Spell, int Strength, double Until)>> _lingering = new();

    /// <summary>A spell's effect has ended on something: its aura lingers, dim (1d6 rounds, minutes, tens of minutes or days by its strength).</summary>
    public static void AuraEnded(World w, GameObject o, Effect e)
    {
        if (e.SpellId < 0 || e.Hidden || e.SubType != EffectConstants.Of(w).Magical || !SpellTable.Exists(w, e.SpellId)) return;
        int strength = SpellStrength(SpellTable.Innate(w, e.SpellId));
        double unit = strength switch { 0 => Round, 1 => Minute, 2 => 10 * Minute, _ => 24 * HourSeconds(w) };
        var list = _lingering.GetOrCreateValue(o);
        list.RemoveAll(x => x.Until <= w.Time || x.Spell == e.SpellId);
        list.Add((e.SpellId, strength, w.Time + Random.Shared.Next(1, 7) * unit));
    }

    static List<Aura> Auras(World w, GameObject o)
    {
        var k = EffectConstants.Of(w);
        var list = new List<Aura>();
        void Spell(int spell, bool dim)
        {
            int level = SpellTable.Exists(w, spell) ? SpellTable.Innate(w, spell) : 0;
            list.Add(new Aura(SpellName(w, spell), SpellStrength(level), SpellTable.School(w, spell), 15 + level, dim));
        }
        void Thing(Item i)
        {
            if (ForkFakeAura.Of(w, i) is { } fake)   // request 766: a false aura reads as it says
            {
                if (fake.Magic) list.Add(new Aura(Name(w, i), fake.Strength, fake.School, 15 + fake.Strength * 3));
                return;
            }
            if (i.Properties.Count == 0) return;
            int cl = ItemCasterLevel(w, i);
            int spell = i.Properties.Where(p => p.Type == 15).Select(p => w.Resources.TwoDA("iprp_spells").GetInt(p.SubType, "SpellIndex", -1)).FirstOrDefault(x => x >= 0, -1);
            list.Add(new Aura(Name(w, i), ItemStrength(cl), spell >= 0 ? SpellTable.School(w, spell) : 0, 15 + cl / 2));
        }
        var spells = o.Effects.Where(e => !e.Hidden && e.SpellId >= 0 && e.SubType == k.Magical).Select(e => e.SpellId).Distinct().ToList();
        foreach (int s in spells) Spell(s, false);
        if (_lingering.TryGetValue(o, out var old))
            foreach (var x in old.Where(x => x.Until > w.Time && !spells.Contains(x.Spell))) Spell(x.Spell, true);
        if (o is AreaOfEffect { SpellId: >= 0 } area) Spell(area.SpellId, false);
        if (o is Item lying) Thing(lying);
        if (o is Creature c)
        {
            foreach (var i in c.Equipment.Values) Thing(i);
            foreach (var i in c.Inventory) Thing(i);
        }
        return list;
    }

    /// <summary>The things around a creature, in sight, that the aura sense reaches.</summary>
    static IEnumerable<GameObject> Around(World w, Creature c, float range, Func<GameObject, bool>? within = null) =>
        c.Area?.Objects.Where(o => o is Creature or Placeable or Item or Door or AreaOfEffect && !o.IsDestroyed && o != c
            && Vector3.Distance(o.Position, c.Position) <= range && (within == null || within(o)) && Society.LineOfSight.Between(w, c, o)).ToList() ?? new();

    static string Describe(World w, Creature c, Aura a, bool sight)
    {
        string text = StrengthNames[a.Strength] + (a.Dim ? "（残留）" : "");
        // One Spellcraft check per aura in sight tells its school.
        if (a.School > 0 && a.School < SchoolNames.Length && CreatureRules.SkillCheck(w, c, SkillSpellcraft, a.Dc)) text += $"，{SchoolNames[a.School]}系";
        return text;
    }

    static string Place(Creature c, GameObject o)
    {
        var d = o.Position - c.Position;
        float feet = d.Length() / 0.3048f;
        double angle = (Math.Atan2(d.Y, d.X) * 180 / Math.PI + 360) % 360;
        string[] names = { "东", "东北", "北", "西北", "西", "西南", "南", "东南" };
        return $"{names[(int)Math.Round(angle / 45) % 8]}方 {feet:0} 尺";
    }

    /// <summary>The highest spell level a creature can still cast, -1 when none.</summary>
    static int HighestSpell(World w, Creature c)
    {
        int best = -1;
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            bool prepares = CreatureRules.MemorizesSpells(w, cc.Class);
            for (int l = 9; l > best; l--)
                if (prepares ? cc.Memorized[l].Any(m => m.Ready && m.Spell >= 0) : cc.KnownSpells[l].Count > 0 && CreatureRules.SlotsLeft(w, c, ci, l) > 0)
                { best = l; break; }
        }
        return best;
    }

    static int _watch;

    /// <summary>
    /// Detect Magic: a 60-foot cone the thief faces, for as long as it concentrates (a minute per class level at most):
    /// the first round whether there is magic, the second how many auras and the strongest, the third and after the
    /// strength and place of each. Turning or moving away starts the study again; attacking, casting or a failed
    /// Concentration check against damage ends it.
    /// </summary>
    static void DetectMagic(World w, Creature c, GameObject? target, Location location)
    {
        if (c.Locals.Floats.GetValueOrDefault(DetectEndLocal) > w.Time) { EndDetect(w, c); return; }
        CreatureRules.AdjustFeatUses(w, c, FeatDetectMagic, -1);
        var aim = target != null && target != c ? target.Position : location.Area == c.Area?.Id && target == null ? location.Position : (Vector3?)null;
        if (aim is { } at && Vector3.Distance(at, c.Position) > 0.1f) c.FacingDegrees = MathF.Atan2(at.Y - c.Position.Y, at.X - c.Position.X) * 180f / MathF.PI;
        int token = ++_watch;
        double end = w.Time + Level(w, c) * Minute;
        c.Locals.Floats[DetectEndLocal] = (float)end;
        c.Locals.Ints["OW_STH_DETECT"] = token;
        uint id = c.Id;
        int round = 0;
        double next = w.Time;
        var place = c.Position;
        float facing = c.FacingDegrees;
        void Tick()
        {
            if (w.Get(id) is not Creature me || me.Locals.Ints.GetValueOrDefault("OW_STH_DETECT") != token) return;
            if (me.IsDead || w.Time >= end || me.Actions.Any(a => a is AttackAction or CastSpellAction)) { EndDetect(w, me); return; }
            float turned = Math.Abs(me.FacingDegrees - facing) % 360;
            if (Vector3.Distance(me.Position, place) > 1f || Math.Min(turned, 360 - turned) > 45) { round = 0; next = w.Time; place = me.Position; facing = me.FacingDegrees; }
            if (w.Time >= next - 1e-3)
            {
                next = w.Time + Round;
                if (round > 0 && me.InCombat) TurnEconomy.Note(w, me, TurnEconomy.Standard);   // concentrating is a standard action
                Report(w, me, ++round);
            }
            w.After(0.5, Tick);
        }
        Tick();
    }

    static void Report(World w, Creature c, int round)
    {
        float ahead = c.FacingDegrees;
        var found = Around(w, c, DetectRange, o =>
        {
            var d = o.Position - c.Position;
            if (d.Length() < 0.5f) return true;
            float off = Math.Abs(MathF.Atan2(d.Y, d.X) * 180f / MathF.PI - ahead) % 360;
            return Math.Min(off, 360 - off) <= 45;   // a quarter circle
        }).SelectMany(o => Auras(w, o).Select(a => (Thing: o, Aura: a))).ToList();
        if (found.Count == 0) { if (round == 1) Say(w, c, "You sense no magic."); return; }
        if (round == 1) Say(w, c, "You sense magic ahead.");
        else if (round == 2) Say(w, c, $"侦测魔法：{found.Count} 道灵光，最强的是{StrengthNames[found.Max(x => x.Aura.Strength)]}。");
        else if (round == 3)
            foreach (var x in found.OrderByDescending(x => x.Aura.Strength)) Say(w, c, $"侦测魔法：{Name(w, x.Thing)}（{Place(c, x.Thing)}）：{Describe(w, c, x.Aura, false)}");
    }

    static void EndDetect(World w, Creature c)
    {
        c.Locals.Floats.Remove(DetectEndLocal);
        c.Locals.Ints.Remove("OW_STH_DETECT");
        Say(w, c, "You stop detecting magic.");
    }

    /// <summary>Damage to a thief concentrating on Detect Magic: Concentration against 10 + the damage, or it ends.</summary>
    public static void TookDamage(World w, Creature c, int damage)
    {
        if (c.Locals.Floats.Count == 0 || !(c.Locals.Floats.GetValueOrDefault(DetectEndLocal) > w.Time)) return;
        if (!CreatureRules.SkillCheck(w, c, SkillConcentration, 10 + damage)) EndDetect(w, c);
    }

    static bool SightRuns(World w, Creature c) => c.Locals.Floats.GetValueOrDefault(SightEndLocal) > w.Time && c.Effects.Any(e => e.Tag == SightTag);

    /// <summary>A feat whose daily uses may be gone but which is still running (so it can be used again).</summary>
    public static bool Running(World w, Creature c, int feat) =>
        feat == FeatArcaneSight ? SightRuns(w, c) : feat == FeatDetectMagic && c.Locals.Floats.GetValueOrDefault(DetectEndLocal) > w.Time;

    /// <summary>
    /// Arcane Sight: for a minute per class level the thief sees every aura within 120 feet in its line of sight, with its
    /// strength and place (told as they come into view). It can be dispelled. Using it again on a creature (a standard
    /// action) tells whether that one casts arcane or divine spells or has spell-like abilities, and how strong its best is.
    /// </summary>
    static void ArcaneSight(World w, Creature c, GameObject? target)
    {
        if (SightRuns(w, c))
        {
            if (target is Creature other && other != c) Study(w, c, other);
            else Look(w, c, new HashSet<(uint, string)>(), true);
            return;
        }
        CreatureRules.AdjustFeatUses(w, c, FeatArcaneSight, -1);
        var k = EffectConstants.Of(w);
        int level = Level(w, c);
        double end = w.Time + level * Minute;
        c.Locals.Floats[SightEndLocal] = (float)end;
        var fx = w.System<EffectSystem>();
        fx.RemoveWhere(c, e => e.Tag == SightTag);
        fx.Apply(new Effect { Type = k.VisualEffect, SubType = k.Magical, Creator = c.Id, SpellId = SightSpell, CasterLevel = level, Tag = SightTag }, k.Temporary, c, (float)(level * Minute));
        var told = new HashSet<(uint, string)>();
        int token = ++_watch;
        c.Locals.Ints["OW_STH_SIGHT"] = token;
        uint id = c.Id;
        Look(w, c, told, true);
        void Tick()
        {
            if (w.Get(id) is not Creature me || me.Locals.Ints.GetValueOrDefault("OW_STH_SIGHT") != token) return;
            if (me.IsDead || w.Time >= end || !SightRuns(w, me))
            {
                me.Locals.Floats.Remove(SightEndLocal);
                me.Locals.Ints.Remove("OW_STH_SIGHT");
                Say(w, me, "Your arcane sight ends.");
                return;
            }
            Look(w, me, told, false);
            w.After(Round, Tick);
        }
        w.After(Round, Tick);
    }

    static void Look(World w, Creature c, HashSet<(uint, string)> told, bool sayNone)
    {
        int shown = 0;
        foreach (var o in Around(w, c, SightRange))
            foreach (var a in Auras(w, o))
                if (told.Add((o.Id, a.What + (a.Dim ? "-" : ""))))
                {
                    shown++;
                    Say(w, c, $"奥术视觉：{Name(w, o)}（{Place(c, o)}）：{Describe(w, c, a, true)}");
                }
        if (shown == 0 && sayNone) Say(w, c, "You sense no magic.");
    }

    static void Study(World w, Creature c, Creature other)
    {
        if (other.Area != c.Area || Vector3.Distance(other.Position, c.Position) > SightRange || !Society.LineOfSight.Between(w, c, other)) { Say(w, c, "You cannot see it."); return; }
        var classes = w.Resources.TwoDA("classes");
        var kinds = other.Classes.Where(x => CreatureRules.IsSpellCaster(w, x.Class)).Select(x => classes.GetInt(x.Class, "Arcane") != 0 ? "奥术施法者" : "神术施法者").Distinct().ToList();
        int best = HighestSpell(w, other);
        var abilities = AbilitiesOf(w, other);
        if (abilities.Count > 0) { kinds.Add("有类法术能力"); best = Math.Max(best, abilities.Max(a => SpellTable.Innate(w, a.Spell))); }
        Say(w, c, $"奥术视觉：{Name(w, other)}：" + (kinds.Count == 0 ? "不会施法，也没有类法术能力。"
            : string.Join("、", kinds) + (best >= 0 ? $"，目前最强的一项是{StrengthNames[SpellStrength(best)]}灵光。" : "，目前没有可用的。")));
    }

    // ------------------------------------------------------------------ using the feats

    public static bool IsAbility(int feat) => feat is >= FeatStealSpell and <= FeatDiscover;

    /// <summary>A creature that lets the thief steal at a touch: of its party, its own associate, or its master.</summary>
    static bool Willing(World w, Creature c, Creature other) =>
        other != c && !other.IsDead && (other.Master == c.Id || c.Master == other.Id || c.Master != GameObject.InvalidId && c.Master == other.Master
            || c.IsPC && other.IsPC && w.System<Society.PartyService>().SameParty(c, other));

    /// <summary>The kind of action (TurnEconomy) a use of the feat takes.</summary>
    public static int TurnCost(World w, Creature c, int feat, int sub, GameObject? target)
    {
        if (IsSteal(feat)) return target is Creature other && Willing(w, c, other) ? TurnEconomy.Standard : TurnEconomy.Free;
        switch (feat)
        {
            case FeatDetectMagic: return Running(w, c, feat) ? TurnEconomy.Free : TurnEconomy.Standard;
            case FeatArcaneSight:
                return !SightRuns(w, c) ? TurnEconomy.Swift : target is Creature studied && studied != c ? TurnEconomy.Standard : TurnEconomy.Free;
            case FeatCastStolen when sub >= SubStolen:
                var s = Held(w, c).FirstOrDefault(x => x.Id == sub - SubStolen);
                return s == null ? TurnEconomy.Free : s.Kind == 0 && Immediate(w, c) ? TurnEconomy.Immediate
                    : (s.Meta & NwRules.MetaQuicken) != 0 ? TurnEconomy.Swift : TurnEconomy.Standard;
            default: return TurnEconomy.Free;
        }
    }

    /// <summary>A Spellthief ability that takes an action: a touch that steals from a willing creature, Detect Magic, studying a creature with Arcane Sight.</summary>
    sealed class AbilityAction : GameAction
    {
        public required int Feat;
        public int Cost = TurnEconomy.Standard;
        public uint Target = GameObject.InvalidId;
        public Location Location = Location.Invalid;
        MoveAction? _move;
        public override int ActionType => 4;   // ACTION_CASTSPELL, as for any feat used
        public override int TurnCost => Cost;

        public override ActionStatus Step(World world, GameObject owner, float dt)
        {
            if (owner is not Creature c || !CastSpellAction.CanAct(world, c) || !Has(world, c, Feat)) return ActionStatus.Failed;
            if (!IsSteal(Feat))
            {
                if (!Running(world, c, Feat) && !CreatureRules.HasFeat(world, c, Feat)) return ActionStatus.Failed;
                if (Feat == FeatDetectMagic) DetectMagic(world, c, world.Get(Target), Location);
                else ArcaneSight(world, c, world.Get(Target));
                return ActionStatus.Done;
            }
            if (world.Get(Target) is not Creature other || other.Area != c.Area || !Willing(world, c, other)) return ActionStatus.Failed;
            float reach = Touch + MoveAction.PersonalSpace(world, c) + MoveAction.PersonalSpace(world, other);
            if (Vector2.Distance(new(c.Position.X, c.Position.Y), new(other.Position.X, other.Position.Y)) > reach)
            {
                _move ??= new MoveAction { TargetObject = other.Id, Target = other.Position, Range = reach - 0.2f, Run = true };
                var s = _move.Step(world, c, dt);
                if (s == ActionStatus.Done) _move = null;
                return s == ActionStatus.Failed ? s : ActionStatus.InProgress;
            }
            if (_move != null) { Movement.Stop(c); _move = null; }
            OnSneakHit(world, c, other, FeatMode(Feat));
            return ActionStatus.Done;
        }

        public override void Cancel(World world, GameObject owner) => _move?.Cancel(world, owner);
    }

    static void Queue(World w, Creature c, GameAction action, bool nextRound)
    {
        if (nextRound) action = new WaitForNextRoundAction { Inner = action };
        if (c.IsPC) ActionQueues.EnqueuePlayerTask(w, c, action); else c.Actions.Add(action);
    }

    /// <summary>
    /// A Spellthief feat used with its sub-radial. The steal feats choose what the next sneak attack takes (again turns
    /// it off; a named spell or energy type is kept as the wish); aimed at a willing creature they steal at a touch (a
    /// standard action). Cast Stolen Spell queues the held spell. False for any other feat.
    /// </summary>
    public static bool Use(World w, Creature c, int feat, int sub, uint target, Location location, bool nextRound = false)
    {
        if (!IsAbility(feat)) return false;
        if (!CreatureRules.HasFeat(w, c, feat) && !Running(w, c, feat)) { Say(w, c, "You have no uses of it left."); return true; }
        var aimed = w.Get(target);
        switch (feat)
        {
            case FeatStealSpell or FeatStealEffect or FeatStealResistance or FeatStealSla or FeatStealSr:
                if (sub >= SubMeta && sub < SubSeen)
                {
                    int bits = c.Locals.Ints[WantMetaLocal] = c.Locals.Ints.GetValueOrDefault(WantMetaLocal) ^ (sub - SubMeta);
                    Say(w, c, bits == 0 ? "指名的法术：没有超魔" : $"指名的法术：{Requests.SpellbookRequests.MetaName(w, bits)}");
                    return true;
                }
                bool chose = sub >= SubSeen;
                if (sub >= SubSeen && sub < SubGiveUp)
                {
                    var seen = SeenSpells(c);
                    if (sub - SubSeen < seen.Count)
                    {
                        c.Locals.Ints[WantLocal] = seen[sub - SubSeen].Spell;
                        c.Locals.Ints[WantMetaLocal] = ForkMetaMagic.Base(seen[sub - SubSeen].Meta);
                    }
                }
                else if (sub >= SubSpell && sub < SubEnergy) { c.Locals.Ints[WantLocal] = sub - SubSpell; c.Locals.Ints[WantMetaLocal] = 0; }
                else if (sub >= SubEnergy && sub < SubStolen) c.Locals.Ints[EnergyLocal] = sub - SubEnergy;
                // A willing creature gives it up at a touch (a standard action).
                if (aimed is Creature ally && Willing(w, c, ally))
                {
                    Queue(w, c, new AbilityAction { Feat = feat, Target = ally.Id }, nextRound);
                    return true;
                }
                int mode = FeatMode(feat);
                if (c.Locals.Ints.GetValueOrDefault(ModeLocal) == mode && !chose) { c.Locals.Ints[ModeLocal] = ModeNone; Say(w, c, "Your sneak attacks steal nothing now."); }
                else
                {
                    c.Locals.Ints[ModeLocal] = mode;
                    Say(w, c, mode switch
                    {
                        ModeSpell => "Your next sneak attack gives up 1d6 to steal a spell.",
                        ModeEffect => "Your next sneak attack gives up 1d6 to steal a spell effect.",
                        ModeResistance => "Your next sneak attack gives up 1d6 to steal energy resistance.",
                        ModeSla => "Your next sneak attack gives up 1d6 to steal a spell-like ability.",
                        _ => "Your next sneak attack gives up 3d6 to steal spell resistance.",
                    });
                }
                return true;
            case FeatCastStolen:
                if (sub >= SubStolen) CastStolen(w, c, sub - SubStolen, target, location, nextRound);
                else if (sub == (SubOption | OptionFuel))
                {
                    bool on = c.Locals.Ints.GetValueOrDefault(FuelLocal) == 0;
                    c.Locals.Ints[FuelLocal] = on ? 1 : 0;
                    Say(w, c, on ? "Stolen spell energy is spent before your own spell slots." : "Stolen spell energy is spent only when your own spell slots run out.");
                }
                else if (sub == (SubOption | OptionImmediate) && Level(w, c) >= 20)
                {
                    bool on = c.Locals.Ints.GetValueOrDefault(ImmediateLocal) == 0;
                    c.Locals.Ints[ImmediateLocal] = on ? 1 : 0;
                    Say(w, c, on ? "You use stolen spell energy as an immediate action." : "You use stolen spell energy with the spell's usual action.");
                }
                else if (sub == (SubOption | OptionDrop)) { Store(w, c, new List<Stolen>()); Say(w, c, "You let the stolen spells go."); }
                else if (sub > SubGiveUp && sub < SubSpell)
                {
                    if (Take(w, c, sub - SubGiveUp) is { } gone) Say(w, c, $"你放弃了窃得的{SpellName(w, gone.Spell, gone.Meta)}。");
                    else Say(w, c, "That stolen spell is gone.");
                }
                else Say(w, c, "Choose a stolen spell.");
                return true;
            case FeatAbsorb:
                bool off = c.Locals.Ints.GetValueOrDefault(NoAbsorbLocal) == 0;
                c.Locals.Ints[NoAbsorbLocal] = off ? 1 : 0;
                Say(w, c, off ? "You no longer absorb spells." : "You absorb spells you save against.");
                return true;
            case FeatDetectMagic or FeatArcaneSight:
                int cost = TurnCost(w, c, feat, sub, aimed);
                if (cost == TurnEconomy.Standard || nextRound) Queue(w, c, new AbilityAction { Feat = feat, Target = target, Location = location, Cost = cost }, nextRound);
                else if (feat == FeatDetectMagic) DetectMagic(w, c, aimed, location);   // stops it
                else
                {
                    if (cost == TurnEconomy.Swift) TurnEconomy.Note(w, c, cost);
                    ArcaneSight(w, c, aimed);
                }
                return true;
            default:
                return true;   // Spellgrace, Discover Spells: always on
        }
    }

    /// <summary>Casts a held spell: queued like any spell, with the caster level and save DC of the one it was taken from.</summary>
    public static bool CastStolen(World w, Creature c, int id, uint target, Location location, bool nextRound = false)
    {
        var s = Held(w, c).FirstOrDefault(x => x.Id == id);
        if (s == null) { Say(w, c, "That stolen spell is gone."); return false; }
        if (s.Kind == 0 && Over(w, c)) { Say(w, c, "Give up a stolen spell first."); return false; }
        bool immediate = s.Kind == 0 && Immediate(w, c);
        var cast = new CastSpellAction
        {
            Spell = s.Spell, Target = target, TargetLocation = location, Cheat = true, CasterLevel = s.CasterLevel,
            SaveDc = s.Dc, SlotlessMeta = s.Meta, StolenId = s.Id, StolenLevel = s.SpellLevel, StolenSlotLevel = s.Level, StolenClass = s.Class,
            StolenAbility = s.Kind == 1, Instant = immediate, Immediate = immediate, FromPlayer = c.IsPC,
            TurnCostOverride = TurnCost(w, c, FeatCastStolen, SubStolen + id, null),
        };
        if (immediate && !nextRound) return CastNow(w, c, cast);
        if (!c.Commandable || !cast.Queued(w, c)) return false;
        Queue(w, c, cast, nextRound);
        return true;
    }

    /// <summary>The sub-radial of a Spellthief feat: (id, name, spell whose icon and aiming to use or -1).</summary>
    public static List<(int Id, string Name, int Spell)> SubOptions(World w, Creature c, int feat)
    {
        var list = new List<(int, string, int)>();
        switch (feat)
        {
            case FeatCastStolen:
                var held = Held(w, c);
                if (!Over(w, c))
                    foreach (var s in held)
                        list.Add((SubStolen + s.Id, SpellName(w, s.Spell, s.Meta) + (s.Kind == 1 ? "（类法术）" : $"（{s.Level} 环）"), s.Spell));
                else
                    foreach (var s in held.Where(x => x.Kind == 1)) list.Add((SubStolen + s.Id, SpellName(w, s.Spell) + "（类法术）", s.Spell));
                list.Add((SubOption | OptionFuel, c.Locals.Ints.GetValueOrDefault(FuelLocal) != 0 ? "窃得的能量：优先使用（点击切换）" : "窃得的能量：法术位用完才用（点击切换）", -1));
                if (Level(w, c) >= 20) list.Add((SubOption | OptionImmediate, c.Locals.Ints.GetValueOrDefault(ImmediateLocal) != 0 ? "直觉动作使用窃得的能量：开（点击切换）" : "直觉动作使用窃得的能量：关（点击切换）", -1));
                foreach (var s in held) list.Add((SubGiveUp + s.Id, $"放弃：{SpellName(w, s.Spell, s.Meta)}", -1));
                list.Add((SubOption | OptionDrop, "放弃全部窃得的法术", -1));
                break;
            case FeatStealSpell:
                list.Add((SubSpell, "随机", -1));
                int max = MaxStolenLevel(Level(w, c));
                var named = new HashSet<int>();
                var seen = SeenSpells(c);
                for (int i = 0; i < seen.Count; i++)
                    if (ForkMetaMagic.Base(seen[i].Meta) != 0) list.Add((SubSeen + i, SpellName(w, seen[i].Spell, seen[i].Meta), -1));
                    else if (named.Add(seen[i].Spell)) list.Add((SubSpell + seen[i].Spell, SpellName(w, seen[i].Spell), -1));
                foreach (int s in c.Classes.SelectMany(x => x.KnownSpells.Take(max + 1)).SelectMany(x => x))
                    if (named.Add(s)) list.Add((SubSpell + s, SpellName(w, s), -1));
                int wish = c.Locals.Ints.GetValueOrDefault(WantMetaLocal);
                foreach (var m in Requests.SpellbookRequests.MetaFeats)
                    list.Add((SubMeta | m.Meta, $"指名超魔：{Requests.SpellbookRequests.MetaName(w, m.Meta)}（{((wish & m.Meta) != 0 ? "开" : "关")}）", -1));
                break;
            case FeatStealEffect:
                list.Add((SubSpell, "随机", -1));
                foreach (int s in Perceived(w, c).SelectMany(x => Stealable(w, x)).Select(g => g.Key).Distinct()) list.Add((SubSpell + s, SpellName(w, s), -1));
                break;
            case FeatStealSla:
                list.Add((SubSpell, "随机", -1));
                foreach (int s in Perceived(w, c).SelectMany(x => AbilitiesOf(w, x)).Select(a => a.Spell).Distinct()) list.Add((SubSpell + s, SpellName(w, s), -1));
                break;
            case FeatStealResistance:
                list.Add((SubEnergy, "随机", -1));
                for (int i = 0; i < Energies.Length; i++) list.Add((SubEnergy + Energies[i], EnergyNames[i], -1));
                break;
        }
        return list;
    }

    /// <summary>The other creatures within 30 m the thief sees.</summary>
    static IEnumerable<Creature> Perceived(World w, Creature c) =>
        c.Area?.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead && Vector3.Distance(o.Position, c.Position) <= 30f && CombatVision.CanSee(w, c, o)).ToList() ?? new();
}
