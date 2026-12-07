using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using OpenWinter.Game.Combat;
using CombatK = OpenWinter.Game.Combat.CombatK;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The eldritch blast thrown natively while the native invocations are played (request 621; CAr p.7, p.130–136). The plain blast
/// (PRC8 spell 2083) and the shapes eldritch spear, chain, cone, line and doom are resolved here with the essence the warlock has
/// on (PRC8's caster local BlastEssence, the essence's real spell) by the book: spell level, DC (<see cref="ForkInvocationsBlast"/>),
/// ranged touch (a critical doubles the dice, as for any ray), spell resistance (vitriolic blast ignores it), half damage to objects
/// (hammer blast: full), the shape's Reflex save for half, the chain's half damage to secondary targets, and the essence's effect.
/// <para>What is not by the book in PRC8 and is fixed here: the DC from the essence's or shape's level (PRC8 used half the invoker
/// level), frightful blast shaken (PRC8 frightened), and the durations of the original (noxious blast's nausea is still PRC8's).</para>
/// <para>The blast falls back to PRC8's script (the handler returns false) for what this does not do yet: hideous blow and eldritch
/// glaive, the essences repelling, noxious, corrupting, deteriorating, incarnum and any other; and whatever PRC8 adds
/// from other classes and feats — a second essence (Lord of All Essences), hellfire blast, spellblast and the theurge's spell, Eldritch
/// Sculptor, Psionic Shot, Wild Frenzy (request 624 takes the prestige classes over).</para>
/// </summary>
public static class ForkInvocationsCast
{
    public const int BlastSpell = PrcKnownControls.BlastSpell;
    public const int Spear = 18058, Chain = 18099, Cone = 18125, Line = 18126, Doom = 18142;
    /// <summary>PRC8's real spells of the essences done here.</summary>
    public const int Frightful = 18060, Sickening = 18067, Beshadowed = 18094, Brimstone = 18095, Hellrime = 18103, Bewitching = 18121,
        Vitriolic = 18136, Utterdark = 18149, Hammer = 18061, Binding = 18138, Hindering = 18129, Penetrating = 18134;
    /// <summary>Baneful blast: one real spell per creature type (inv_blastessence keeps the type in EssenceData).</summary>
    public const int BanefulFirst = 18073, BanefulLast = 18093;
    const int Forsaker = 75, BattleCaster = 23589, EldritchSculptor = 4469, PsionicShot = 4824, GreaterPsionicShot = 4825, WildFrenzy = 17277;
    public const string BurningLocal = "OW_INV_BRIMSTONE";
    const float Foot = 0.3048f;

    static readonly int[] Handled = [BlastSpell, Spear, Chain, Cone, Line, Doom];

    [ModuleInitializer]
    internal static void Register() => ForkNativeSpells.Register(ForkInvocations.System, Throw, Handled);

    /// <summary>The fork_invocation row label of a PRC8 real spell (the essence or shape), or "".</summary>
    public static string LabelOf(World w, int realSpell)
    {
        if (realSpell <= 0) return "";
        var t = w.Resources.TwoDA(ForkInvocations.InvocationTable);
        for (int r = 0; r < t.RowCount; r++)
            if (ForkInvocations.SpellOfRow(t, r) == realSpell) return t.Get(r, "Label");
        return "";
    }

    /// <summary>Whether this essence (PRC8 real spell; 0 none) is one the native blast knows.</summary>
    public static bool KnowsEssence(int essence) => essence == 0 || essence is Frightful or Sickening or Beshadowed or Brimstone or Hellrime
        or Bewitching or Vitriolic or Utterdark or Hammer or Binding or Hindering or Penetrating || essence is >= BanefulFirst and <= BanefulLast;

    /// <summary>What PRC8 adds to the blast from elsewhere, which only its script does: then the script throws it.</summary>
    public static bool LeftToScript(World w, Creature c, int essence)
    {
        if (!KnowsEssence(essence) && ForkInvocationsBlast.Row(w, LabelOf(w, essence)) is not { Native: true }) return true;
        var l = c.Locals.Ints;
        if (l.GetValueOrDefault(PrcKnownControls.Essence2) != 0 || l.GetValueOrDefault("ET_SPELL_CURRENT") != 0) return true;
        if (c.Feats.Contains(EldritchSculptor) || c.Feats.Contains(PsionicShot) || c.Feats.Contains(GreaterPsionicShot)) return true;
        return c.Effects.Any(e => e.SpellId == WildFrenzy);
    }

    static bool Throw(NativeSpell n)
    {
        var w = n.World;
        if (n.Caster is not Creature c) return false;
        int essence = c.Locals.Ints.GetValueOrDefault(PrcKnownControls.Essence1);
        if (LeftToScript(w, c, essence)) return false;
        var plan = PlanFor(w, c, essence, n.SpellId);
        if (plan == null) return false;
        if (CreatureRules.ClassLevel(c, Forsaker) > 0)
        {
            Tell(w, c, "Forsakers cannot use invocations.");
            return true;
        }
        if (SpellFailed(w, c)) return true;
        n.Info.CasterLevel += PowerBonus(w, c);
        new Blast(n, c, plan, essence, ForkHellfire.BeginBlast(w, c), ForkDivineGift.TakeBlast(c)).Go();
        return true;
    }

    static NativeSpell Handmade(World w, Creature c, GameObject target) => new(w, c, new SpellCastInfo
    {
        SpellId = BlastSpell, CasterLevel = Math.Max(1, PrcKnownLearning.Level(w, c, ForkInvocationsClass.Warlock)) + PowerBonus(w, c),
        Target = target.Id, TargetLocation = target.Location, ClassType = NwRules.ClassInvalid,
    }, 0);

    /// <summary>
    /// Request 624 item 4: the plain blast (a single ray, with the essence chosen) thrown at <paramref name="target"/> by the engine, as Spellblast and Greatreach Blast need. <paramref name="onHit"/> is run on the target when the
    /// ray hits it (whether or not spell resistance then turns the blast away: what rides it was already delivered by the touch). False when nothing could be thrown (no plan for the essence).
    /// </summary>
    public static bool ThrowAt(World w, Creature c, GameObject target, Action<GameObject>? onHit = null)
    {
        int essence = c.Locals.Ints.GetValueOrDefault(PrcKnownControls.Essence1);
        var plan = PlanFor(w, c, essence, BlastSpell);
        if (plan == null) return false;
        new Blast(Handmade(w, c, target), c, plan with { Area = "" }, essence, ForkHellfire.BeginBlast(w, c), ForkDivineGift.TakeBlast(c), onHit).Go();
        return true;
    }

    /// <summary>Request 624 items 3 and 4 (Eldritch Spellweave): only the essence's own effect (with its save) on a creature a woven spell was cast at. False when the essence has none.</summary>
    public static bool ApplyEssence(World w, Creature c, Creature target, int essence)
    {
        if (PlanFor(w, c, essence, BlastSpell) is not { Effect.Length: > 0 } plan) return false;
        new Blast(Handmade(w, c, target), c, plan, essence).Weave(target);
        return true;
    }

    /// <summary>The spell level of an essence invocation (the woven spell must be at least this level).</summary>
    public static int EssenceLevel(World w, int essence) => LevelOf(w, essence);

    /// <summary>
    /// The blast's damage to one target. MM p.310: an incorporeal creature has a 50% chance to ignore damage from a corporeal source, so an energy essence's (fire, cold, acid, electricity, sonic) can be turned away;
    /// the plain blast, negative energy and hellfire are never. <paramref name="ghost"/> (fork_inv_blast column Ghost: Spirit Blast) strikes it as usual.
    /// </summary>
    public static int Hurt(World w, Creature c, GameObject t, int amount, int damageType, int spell, bool ghost = false)
    {
        if (!ghost && t is Creature spirit)
        {
            amount = ForkIncorporeal.Corporeal(w, spirit, c, spell, new Dictionary<int, int> { [damageType] = amount })[damageType];
            if (amount <= 0) { Tell(w, c, "Incorporeal: 50%"); return 0; }
        }
        return HitPoints.Damage(w, t, c.Id, amount, damageType, 0);
    }

    public const string ExtraDiceTable = "fork_inv_dice";

    /// <summary>
    /// Request 624 item 2: dice the blast gains from a class that does not add to the invoker's level (Enlightened Soul: +1d6 at 2nd, 4th, 6th, 8th and 10th level). fork_inv_dice.2da: Class, From (the class level it starts at),
    /// Every (levels between one die and the next, 1 by default), Dice (what each step gives, 1 by default), Max (the most steps, no limit by default). Each row counts alone; a creature without the class gets none.
    /// </summary>
    public static int ExtraDice(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ExtraDiceTable);
        int total = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int cls = t.GetInt(r, "Class", -1);
            int level = cls < 0 ? 0 : CreatureRules.ClassLevel(c, cls);
            if (level <= 0) continue;
            int from = Math.Max(1, t.GetInt(r, "From", 1)), every = Math.Max(1, t.GetInt(r, "Every", 1)), dice = t.GetInt(r, "Dice", 1), max = t.GetInt(r, "Max", int.MaxValue);
            if (level >= from) total += dice * Math.Min(max, (level - from) / every + 1);
        }
        return total;
    }

    /// <summary>The plan of this blast (null: a shape or essence the table does not have).</summary>
    public static ForkInvocationsBlast.Plan? PlanFor(World w, Creature c, int essence, int spell)
    {
        var e = essence == 0 ? null : ForkInvocationsBlast.Row(w, LabelOf(w, essence));
        if (essence != 0 && e == null) return null;
        var s = spell == BlastSpell ? null : ForkInvocationsBlast.Row(w, LabelOf(w, spell));
        if (spell != BlastSpell && s == null) return null;
        int level = PrcKnownLearning.Level(w, c, ForkInvocationsClass.Warlock);
        bool focus = AbilityFocus(w, c, BlastSpell) || AbilityFocus(w, c, essence) || AbilityFocus(w, c, spell);
        var plan = ForkInvocationsBlast.Build(level, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha), e, LevelOf(w, essence), s, LevelOf(w, spell), focus);
        // the dice as PRC8 counts them: the epic levels and Epic Eldritch Blast feats (CAr p.7 stops at 20th level)
        return plan == null ? null : plan with { Dice = PrcKnownControls.BlastDice(w, c, level) + ExtraDice(w, c), Dc = plan.Dc + PowerBonus(w, c) };
    }

    /// <summary>Fey Power and Fiendish Power (CM p.43): a warlock's invocations at +1 caster level and +1 to their save DCs.</summary>
    public const int FeyPower = 29348, FiendishPower = 29353;

    /// <summary>
    /// What Fey Power or Fiendish Power adds to an invocation (tabletop rules; the two are never both had, heritage feats exclude each other). The caster
    /// level is added to the cast's own (its spell resistance roll, its durations), not to the blast's dice, which follow the invoker level.
    /// </summary>
    public static int PowerBonus(World w, Creature c) => ForkRaceGaps.Tabletop(w) && (c.Feats.Contains(FeyPower) || c.Feats.Contains(FiendishPower)) ? 1 : 0;

    static int LevelOf(World w, int realSpell)
    {
        if (realSpell <= 0 || realSpell == BlastSpell) return 0;
        var t = w.Resources.TwoDA(ForkInvocations.InvocationTable);
        for (int r = 0; r < t.RowCount; r++)
            if (ForkInvocations.SpellOfRow(t, r) == realSpell) return t.GetInt(r, "SpellLevel", 0);
        return 0;
    }

    /// <summary>PRC8 splits Ability Focus by invocation: FEAT_ABFOC_ and the invocation's label. One is enough (the blast is one ability).</summary>
    internal static bool AbilityFocus(World w, Creature c, int realSpell)
    {
        string label = realSpell == BlastSpell ? "ELDRITCH_BLAST" : LabelOf(w, realSpell).ToUpperInvariant();
        if (label.Length == 0) return false;
        var feats = w.Resources.TwoDA("feat");
        for (int r = 0; r < feats.RowCount; r++)
            if (feats.Get(r, "LABEL").Equals("FEAT_ABFOC_" + label, StringComparison.OrdinalIgnoreCase)) return c.Feats.Contains(r);
        return false;
    }

    /// <summary>
    /// Arcane spell failure of an invocation (CAr p.6; PRC8 InvocationASFCheck): a warlock ignores light armour's chance, and
    /// medium armour's with Battle Caster; a shield and the rest count. Failing shows the game's own line (52946).
    /// </summary>
    internal static bool SpellFailed(World w, Creature c)
    {
        int ac = c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) ? CreatureRules.ArmourItemAC(w, armour) : 0;
        bool free = ac <= 3 || ac <= 5 && c.Feats.Contains(BattleCaster);
        int chance = CreatureRules.ArcaneSpellFailure(w, c, skipArmour: free);
        if (chance <= 0 || Random.Shared.Next(100) >= chance) return false;
        if (c.IsPC) w.Output?.SendMessage(c, w.Resources.TlkString(52946));
        return true;
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }

    internal static int DamageType(string name) => name.ToLowerInvariant() switch
    {
        "fire" => CombatK.DamageFire, "cold" => CombatK.DamageCold, "acid" => CombatK.DamageAcid, "negative" => CombatK.DamageNegative,
        "electrical" => CombatK.DamageElectrical, "sonic" => CombatK.DamageSonic, _ => CombatK.DamageMagical,
    };

    /// <summary>One throw: the targets, the rolls, the damage, the essence.</summary>
    sealed class Blast(NativeSpell n, Creature c, ForkInvocationsBlast.Plan plan, int essence, int hellfireDice = 0, int gift = 0, Action<GameObject>? onHit = null)
    {
        readonly World w = n.World;
        readonly EffectConstants k = EffectConstants.Of(n.World);
        readonly int type = DamageType(plan.Damage);

        public void Weave(Creature t) => Essence(t, half: false);

        public void Go()
        {
            switch (plan.Area.ToLowerInvariant())
            {
                case "cone": Area(n.Cone(plan.Feet * Foot)); break;
                case "line": Area(n.Line(plan.Feet * Foot)); break;
                case "burst": Area(n.Burst(plan.Feet * Foot)); break;
                case "chain": Chained(); break;
                default: if (n.Target is { } t) Ray(t); break;
            }
        }

        // Request 628: the blast thrown as an empowered, maximized or heightened spell-like ability (MM p.303, CAr): maximized dice are
        // all sixes, empowered adds half the roll (both: the maximum plus half the roll), heightened raises the DC.
        int Roll()
        {
            int roll = w.System<Combat.CombatSystem>().Dice.Roll(plan.Dice, 6);
            int total = (n.Meta & NwRules.MetaMaximize) != 0 ? plan.Dice * 6 : roll;
            if ((n.Meta & NwRules.MetaEmpower) != 0) total += roll / 2;
            if (c.Effects.Any(e => e.Tag == ForkDivineGift.Tag + ForkDivineGift.WildFrenzy)) total += 2;   // request 624: Wild Frenzy's +2 damage
            return total;
        }

        int Dc => plan.Dc + ForkMetaMagic.HeightenBy(n.Meta);

        void Ray(GameObject t)
        {
            int hit = n.Touch(t);
            Beam(t, hit == 0);
            if (hit == 0) return;
            int dice = Roll() * (hit == 2 ? 2 : 1);
            Strike(t, dice, half: false);
            onHit?.Invoke(t);
        }

        // Eldritch chain (CAr p.133): the first target, then one more per five levels, each within 30 ft of the one before, each with
        // its own touch attack and spell resistance; secondary targets take half; a miss ends the chain.
        void Chained()
        {
            if (n.Target is not { } first) return;
            int hit = n.Touch(first);
            Beam(first, hit == 0);
            if (hit == 0) return;
            int dice = Roll() * (hit == 2 ? 2 : 1);
            Strike(first, dice, half: false);
            var done = new HashSet<uint> { first.Id, c.Id };
            var from = first;
            for (int i = 0; i < plan.ChainTargets; i++)
            {
                var next = w.AllObjects.OfType<Creature>()
                    .Where(x => x.Area == from.Area && !done.Contains(x.Id) && !HitPoints.IsDead(x) && n.Hostile(x)
                        && System.Numerics.Vector3.Distance(x.Position, from.Position) <= plan.Feet * Foot)
                    .OrderBy(x => System.Numerics.Vector3.Distance(x.Position, from.Position)).FirstOrDefault();
                if (next == null) return;
                done.Add(next.Id);
                int h = n.Touch(next);
                Beam(next, h == 0, from);
                if (h == 0) return;
                Strike(next, Roll() * (h == 2 ? 2 : 1), half: true);
                from = next;
            }
        }

        // Cone, line, doom: no attack roll; Reflex for half (CAr p.133).
        void Area(IReadOnlyList<GameObject> targets)
        {
            int dice = Roll();
            foreach (var t in targets)
            {
                if (t == c) continue;   // an area blast hits everyone in it but the warlock
                int dealt = dice;
                if (plan.DamageSave.Length > 0)
                {
                    int saved = n.Save(t, NativeSpell.Reflex, 0, Dc);
                    if (saved == 2) continue;
                    if (saved == 1) dealt /= 2;
                }
                Strike(t, dealt, half: false);
            }
        }

        void Strike(GameObject t, int damage, bool half)
        {
            if (t is not Creature && essence != Hammer) damage = Math.Max(1, damage / 2);   // objects: half (hammer blast: full)
            if (essence is >= BanefulFirst and <= BanefulLast && t is Creature bc && bc.Race == ((c.Locals.Ints.GetValueOrDefault("EssenceData") >> 16) & 0xFF) - 1)
                damage += w.System<Combat.CombatSystem>().Dice.Roll(2, 6);
            if (half) damage = Math.Max(1, damage / 2);
            bool resisted = !plan.IgnoreSR && Resisted(t);
            if (resisted) return;
            if (gift == ForkDivineGift.HealingBlast)   // request 624 item 3: heals the living, harms the undead, does nothing to constructs and objects
            {
                if (t is not Creature healed || healed.Race == CombatK.RaceConstruct) return;
                if (healed.Race != CombatK.RaceUndead) { HitPoints.Heal(w, healed, damage); Visual(healed); return; }
            }
            if (plan.PerDie > 0 && t is Creature kin && VsRace(kin)) damage += plan.PerDie * plan.Dice;   // request 624 item 2: mind-fire against the undead, holy fire against evil outsiders
            // request 677: Incarnum Blast, 1d6 more for each point of essentia in it against the living of an opposed alignment
            if (plan.VsOpposed && t is Creature foe && Living(foe) && Opposed(c, foe) && ForkIncarnum.InvestedInInvocation(c, essence) is > 0 and var points)
                damage += w.System<Combat.CombatSystem>().Dice.Roll(points, 6);
            Hurt(w, c, t, damage, type, n.SpellId, plan.Ghost);
            if (hellfireDice > 0 && t is Creature) n.Damage(t, ForkHellfire.Roll(w, hellfireDice), CombatK.DamageMagical);   // request 624 item 5: hellfire, not fire
            Visual(t);
            if (gift == ForkDivineGift.CorruptingBlast && t is Creature marked && !HitPoints.IsDead(marked)) ForkDivineGift.Corrupt(w, c, marked);
            if (t is Creature tc && !HitPoints.IsDead(tc)) Essence(tc, half);
        }

        bool VsRace(Creature t) =>
            plan.VsRace.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(r => int.TryParse(r, out int race) && t.Race == race)
            || plan.VsEvil && t.Race == 20   /* RACIAL_TYPE_OUTSIDER */ && t.GoodEvil <= 30;

        // Penetrating blast (DrM): +4 on the caster level check against spell resistance, as a one-time bonus of request 345
        // (OW_NEXT_ROLL_BONUS_SPELLRESISTANCE) put back when the target had no resistance to roll against.
        bool Resisted(GameObject t)
        {
            if (essence != Penetrating) return n.Resisted(t);
            const string local = ForkOnceBonus.NextPrefix + "SPELLRESISTANCE";
            int before = c.Locals.Ints.GetValueOrDefault(local);
            c.Locals.Ints[local] = before + 4;
            try { return n.Resisted(t); }
            finally
            {
                if (c.Locals.Ints.ContainsKey(local))
                {
                    if (before == 0) c.Locals.Ints.Remove(local); else c.Locals.Ints[local] = before;
                }
            }
        }

        void Essence(Creature t, bool half)
        {
            if (plan.Effect.Length == 0) return;
            if (plan.Living && !Living(t)) return;
            if (plan.VsOpposed && !(Living(t) && Opposed(c, t))) return;   // request 677
            float seconds = plan.EffectRounds * 6f;
            int save = plan.EffectSave.ToLowerInvariant() switch { "fort" => NativeSpell.Fortitude, "reflex" => NativeSpell.Reflex, "will" => NativeSpell.Will, _ => 0 };
            int saveType = plan.Mind ? k["SAVING_THROW_TYPE_MIND_SPELLS"] : 0;
            if (essence == Frightful) saveType = k["SAVING_THROW_TYPE_FEAR"];
            if (essence == Brimstone) saveType = k["SAVING_THROW_TYPE_FIRE"];
            if (save != 0 && n.Save(t, save, saveType, Dc) != 0) return;
            if (plan.EssentiaLoss > 0 && ForkIncarnum.EssentiaPool(w, t) > 0) ForkIncarnum.Hurt(w, t, plan.EssentiaLoss);   // request 677
            switch (plan.Effect.ToLowerInvariant())
            {
                case "shaken":
                    if (!ForkConditions.IsShaken(t)) w.System<Combat.CombatSystem>().Frighten(c, t, plan.EffectRounds, false);
                    break;
                case "sickened":
                    if (!ForkConditions.Has(t, ForkConditions.Sickened)) Sicken(t, seconds);
                    break;
                case "blind": Apply(t, "BLINDNESS", seconds); break;
                case "confused": Apply(t, "CONFUSED", seconds); break;
                case "stunned": Apply(t, "STUNNED", seconds); break;
                case "slowed": Apply(t, "SLOW", seconds); break;
                case "dexpenalty":
                    w.System<EffectSystem>().RemoveWhere(t, e => e.Tag == HellrimeTag);
                    var dex = Make("ABILITY_DECREASE", NwRules.AbilityDex, int.TryParse(plan.Amount, out int a) ? a : 4);
                    dex.Tag = HellrimeTag;
                    Put(dex, t, seconds);
                    break;
                case "neglevel":
                    Put(Make("NEGATIVELEVEL", int.TryParse(plan.Amount, out int lv) ? lv : 2), t, seconds);
                    break;
                case "lowersr": Put(Make("SPELL_RESISTANCE_DECREASE", int.TryParse(plan.Amount, out int sr) ? sr : 5), t, seconds); break;
                case "burning": Burn(t, plan.EffectRounds); break;
                case "acidafter": Corrode(t, plan.EffectRounds, half); break;
                case "anchor":   // request 624 item 2: Holy Blast anchors the evil outsiders it hits; no rounds in the row = 1 minute per caster level (PHB p.221)
                    if (VsRace(t))
                    {
                        var held = ForkDimensionalAnchor.Make(w);
                        held.Creator = c.Id; held.SpellId = n.SpellId;
                        w.System<EffectSystem>().RemoveWhere(t, e => e.Strings.Length > 3 && e.Strings[3] == ForkDimensionalAnchor.Mark && e.Creator == c.Id);
                        Put(held, t, seconds > 0 ? seconds : n.CasterLevel * 60f);
                    }
                    break;
            }
        }

        const string HellrimeTag = "OW_INV_HELLRIME";

        /// <summary>Opposed on at least one axis: good against evil, lawful against chaotic; a neutral component opposes nothing.</summary>
        static bool Opposed(Creature a, Creature b) => Against(a.GoodEvil, b.GoodEvil) || Against(a.LawfulChaotic, b.LawfulChaotic);

        static bool Against(int a, int b) => a >= 70 && b <= 30 || a <= 30 && b >= 70;

        static bool Living(Creature t) => t.Race is not (CombatK.RaceUndead or CombatK.RaceConstruct);

        Effect Make(string kind, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + kind], SubType = k.Supernatural, Creator = c.Id, SpellId = n.SpellId, CasterLevel = n.CasterLevel };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }

        void Put(Effect e, GameObject t, float seconds) =>
            w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Instant, t, Math.Max(0, seconds));

        void Apply(Creature t, string kind, float seconds) => Put(Make(kind), t, seconds);

        // Sickened (PHB 3.5 glossary): -2 on attack rolls, weapon damage, saves and skill checks; marked so the engine counts its ability checks too.
        void Sicken(Creature t, float seconds)
        {
            foreach (var e in new[]
            {
                Make("ATTACK_DECREASE", 2, CombatK.AttackBonusMisc), Make("DAMAGE_DECREASE", 2, CombatK.DamageBaseWeapon),
                Make("SAVING_THROW_DECREASE", NwRules.SaveAll, 2, NwRules.SaveTypeAll), Make("SKILL_DECREASE", NwRules.SkillAll, 2),
            })
                Put(ForkConditions.MarkEffect(e, ForkConditions.Sickened, 0, 0), t, seconds);
        }

        // Brimstone blast (CAr p.133): on fire for 1 round per five levels, 2d6 fire each round; a creature already burning from one is not set on fire again.
        void Burn(Creature t, int rounds)
        {
            if (t.Locals.Ints.GetValueOrDefault(BurningLocal) != 0) return;
            t.Locals.Ints[BurningLocal] = 1;
            for (int i = 1; i <= rounds; i++)
            {
                bool last = i == rounds;
                w.After(6.0 * i, () =>
                {
                    if (t.IsDestroyed) return;
                    if (!HitPoints.IsDead(t)) { Hurt(w, c, t, w.System<Combat.CombatSystem>().Dice.Roll(2, 6), CombatK.DamageFire, n.SpellId, plan.Ghost); Visual(t, CombatK.DamageFire); }
                    if (last) t.Locals.Ints.Remove(BurningLocal);
                }, persist: false);
            }
        }

        // Vitriolic blast (CAr p.136): 2d6 acid in each following round, one round per five levels; a secondary chain target's is halved too.
        void Corrode(Creature t, int rounds, bool half)
        {
            for (int i = 1; i <= rounds; i++)
                w.After(6.0 * i, () =>
                {
                    if (t.IsDestroyed || HitPoints.IsDead(t)) return;
                    int d = w.System<Combat.CombatSystem>().Dice.Roll(2, 6);
                    Hurt(w, c, t, half ? Math.Max(1, d / 2) : d, CombatK.DamageAcid, n.SpellId, plan.Ghost);
                    Visual(t, CombatK.DamageAcid);
                }, persist: false);
        }

        void Beam(GameObject t, bool miss, GameObject? from = null)
        {
            string vfx = type switch
            {
                CombatK.DamageFire => "VFX_BEAM_FIRE", CombatK.DamageCold => "VFX_BEAM_COLD", CombatK.DamageNegative => "VFX_BEAM_BLACK",
                _ => "VFX_BEAM_DISINTEGRATE",
            };
            var e = new Effect { Type = k["EFFECT_TYPE_BEAM"], SubType = k.Magical, Creator = c.Id, SpellId = n.SpellId };
            e.Ints[0] = k[vfx]; e.Ints[1] = k["BODY_NODE_HAND"]; e.Ints[2] = miss ? 1 : 0;
            e.Objects[0] = (from ?? c).Id;
            w.System<EffectSystem>().Apply(e, k.Temporary, t, 1f);
        }

        void Visual(GameObject t, int damageType = -1)
        {
            string vfx = (damageType < 0 ? type : damageType) switch
            {
                CombatK.DamageFire => "VFX_IMP_FLAME_M", CombatK.DamageCold => "VFX_IMP_FROST_S", CombatK.DamageAcid => "VFX_IMP_ACID_S",
                CombatK.DamageNegative => "VFX_IMP_NEGATIVE_ENERGY", _ => "VFX_IMP_LIGHTNING_S",
            };
            var e = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = c.Id };
            e.Ints[0] = k[vfx];
            w.System<EffectSystem>().Apply(e, k.Instant, t, 0);
        }
    }
}
