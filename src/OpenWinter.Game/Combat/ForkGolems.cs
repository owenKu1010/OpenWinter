using System.Numerics;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>One swing of <paramref name="c"/>'s own weapon at <paramref name="target"/>, outside its round (a rope whirlwind's blow). Null when it has no weapon to swing.</summary>
    public AttackOutcome? FreeAttack(Creature c, Creature target)
    {
        if (Creature is not { } r) return null;
        var a = Rules.Context(c, target, OpportunityWeapon(r, c), false, Dice);
        return Resolve(a);
    }
}

/// <summary>
/// The Monster Manual 3 golems' own abilities (request 440, tabletop rules only), switched on by creature locals the blueprint sets (OW_GOLEM = 1 for
/// the ones that act by themselves). Defence, when a melee blow lands on the golem: OW_ACID_TOUCH (string dice, a bare-handed or natural-weapon
/// attacker takes them as acid), OW_RUPTURE (a blow of at least that much damage sets off the fork_breath row named by the string OW_RUPTURE_BREATH,
/// a free burst) and OW_STICKY (a Reflex DC: the attacker's weapon sticks to it and drops at its feet; a natural weapon's user is grappled).
/// OW_DEATH_BREATH (a fork_breath row) goes off when it dies. By itself every second in a fight: OW_AUTO_BREATH (a fork_breath row's label,
/// breathed at its target when in range), OW_BERSERK (1 = it may go berserk: 1 percent more each round in a fight, then it attacks whoever is
/// nearest, friends too; the engine writes OW_BERSERKING), OW_ROPE_WHIRL (1: every 1d4 rounds a blow at each creature within 10 feet).
/// OW_GARROTE (a Fortitude DC): a grapple damage check it wins by 10 stuns a living victim for a round (<see cref="Garrote"/>).
/// OW_DISASSEMBLE (1): <see cref="Disassemble"/> once a day it falls into a heap of rope for fast healing 10.
/// </summary>
public sealed class ForkGolems : IWorldSystem
{
    public const string Local = "OW_GOLEM", AcidTouch = "OW_ACID_TOUCH", Rupture = "OW_RUPTURE", RuptureBreath = "OW_RUPTURE_BREATH", DeathBreath = "OW_DEATH_BREATH",
        AutoBreath = "OW_AUTO_BREATH", Berserk = "OW_BERSERK", Berserking = "OW_BERSERKING", BerserkPercent = "OW_BERSERK_PCT", RopeWhirl = "OW_ROPE_WHIRL",
        GarroteLocal = "OW_GARROTE", DisassembleLocal = "OW_DISASSEMBLE", Disassembled = "OW_DISASSEMBLED", DisassembleDay = "OW_DISASSEMBLE_DAY", Sticky = "OW_STICKY",
        HeapTag = "OW_GOLEM_HEAP", HitAbility = "OW_HIT_ABILITY", SoiledWound = "OW_SOILED_WOUND", PrismTouch = "OW_PRISM_TOUCH", BlindAura = "OW_BLIND_AURA";
    public const float Round = 6f, Interval = 1f, TenFeet = 3.048f;
    public const int Done = 1, Not = 0, Used = -1, Classic = -5;

    readonly World _w;
    float _timer;
    public ForkGolems(World w) => _w = w;
    public int Order => 104;

    static bool On(World w) => ForkRaceGaps.Tabletop(w);

    /// <summary>OW_DEATH_BREATH goes off when the golem dies (the hit point rules call it; no static event, which would hold every World).</summary>
    public static void Died(World w, Creature c)
    {
        if (w.Get(c.Id) != c || !On(w)) return;
        if (c.Locals.Strings.GetValueOrDefault(DeathBreath) is { Length: > 0 } label)
            w.System<CombatSystem>().Breath(c, label, null, 0, free: true);
    }

    public static bool IsDisassembled(Creature c) => c.Locals.Ints.GetValueOrDefault(Disassembled) != 0;

    public const string StuckLocal = "OW_STUCK_DC", StuckToLocal = "OW_STUCK_TO";

    /// <summary>
    /// A creature within reach pulls a weapon stuck to a golem (OW_STICKY) free: a Strength check against the difficulty it stuck with (<c>OW_STUCK_DC</c>, 20 for the web golem), tearing it off
    /// with the slime; the weapon is let go where it lies. 1 freed, 0 the check failed, -1 nothing stuck there or too far. A golem that is gone lets go of it by itself (the request frees it at once).
    /// </summary>
    public static int Pull(World w, Creature c, Item item)
    {
        int dc = item.Locals.Ints.GetValueOrDefault(StuckLocal);
        if (item.IsDestroyed || dc <= 0 || item.Area != c.Area || System.Numerics.Vector3.Distance(item.Position, c.Position) > 3f) return -1;
        var golem = w.Get<Creature>((uint)item.Locals.Ints.GetValueOrDefault(StuckToLocal));
        if (golem != null && !golem.IsDead && !golem.IsDestroyed)
        {
            int roll = w.System<CombatSystem>().Dice.Roll(20) + CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr);
            if (roll < dc) { ForkManeuvers.Tell(w, c, $"The weapon will not come free ({roll} against {dc})."); return 0; }
        }
        item.Locals.Ints.Remove(StuckLocal); item.Locals.Ints.Remove(StuckToLocal);
        item.Locals.Touch(StuckLocal); item.Locals.Touch(StuckToLocal);
        Inventory.ForkItemLock.Set(w, item, false);
        ForkManeuvers.Tell(w, c, "The weapon comes free of the slime.");
        return 1;
    }

    /// <summary>A melee blow on the golem (<see cref="CombatSystem"/> calls it after the blow lands).</summary>
    public static void Defend(World w, AttackContext a, int dealt)
    {
        if (a.Ranged || a.Target is not Creature golem || golem == a.Attacker || golem.IsDead || golem.Locals.Ints.Count == 0 && golem.Locals.Strings.Count == 0 || !On(w)) return;
        var att = a.Attacker;
        if (att.IsDead) return;
        bool bare = a.Weapon == null || NaturalWeapons.Is(a.Weapon);
        var combat = w.System<CombatSystem>();
        if (bare && golem.Locals.Ints.GetValueOrDefault(PrismTouch) > 0) Prism(w, golem, att, a.Dice);
        if (bare && golem.Locals.Strings.GetValueOrDefault(AcidTouch) is { Length: > 0 } dice && Dice(dice) is var (n, die))
            HitPoints.Damage(w, att, golem.Id, a.Dice.Roll(n, die), CombatK.DamageAcid);
        if (golem.Locals.Ints.GetValueOrDefault(Sticky) is > 0 and var dc && !att.IsDead && combat.SavingThrow(att, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, golem) == 0)
        {
            if (!bare && a.Weapon is { } stuck)
            {
                w.System<InventorySystem>().Detach(stuck);
                w.AddToArea(stuck, golem.Area!, golem.Position, 0);
                // MM3 web golem: the weapon is held fast to the body and has to be pulled free with a Strength check against the same difficulty (Pull); it can't be taken till then.
                stuck.Locals.Ints[StuckLocal] = dc; stuck.Locals.Ints[StuckToLocal] = (int)golem.Id;
                stuck.Locals.Touch(StuckLocal); stuck.Locals.Touch(StuckToLocal);
                Inventory.ForkItemLock.Set(w, stuck, true);
                ForkManeuvers.Tell(w, att, "Your weapon sticks to the golem and is torn from your hand.");
            }
            else if (bare) w.System<GrappleSystem>().Begin(golem, att, 20, 1);
        }
        if (golem.Locals.Ints.GetValueOrDefault(Rupture) is > 0 and var threshold && dealt >= threshold
            && golem.Locals.Strings.GetValueOrDefault(RuptureBreath) is { Length: > 0 } label)
            combat.Breath(golem, label, att, 0, free: true);
    }

    /// <summary>
    /// The golem's own blow landed (<see cref="CombatSystem"/> calls it): the string OW_HIT_ABILITY on the attacker, "Cha:1d6:Will:16" (ability, dice
    /// or number, the save and its DC), costs the creature struck that ability damage unless it passes the save (the gloom golem's touch of sorrow, a
    /// poison bite's Strength damage). Only blows that did damage; not the dead or constructs.
    /// </summary>
    public static void OnHit(World w, AttackContext a, int dealt)
    {
        if (dealt <= 0 || a.Ranged || a.Target is not Creature t || t == a.Attacker || t.IsDead || !On(w)) return;
        if (a.Attacker.Locals.Ints.GetValueOrDefault(PrismTouch) > 0) Prism(w, a.Attacker, t, a.Dice);
        if (a.Attacker.Locals.Strings.GetValueOrDefault(SoiledWound) is { Length: > 0 } soil && t.Race is not (CombatK.RaceUndead or CombatK.RaceConstruct) && Dice(soil) is var (sn, sd))
        {
            // request 469 (LM grave dirt golem, Soiled Wound): the grave dirt in the wound does the dice again, as negative energy, in the next round
            int extra = a.Dice.Roll(sn, sd);
            uint by = a.Attacker.Id;
            w.After(Round, () => { if (!t.IsDead && !t.IsDestroyed) HitPoints.Damage(w, t, by, extra, CombatK.DamageNegative); });
        }
        if (a.Attacker.Locals.Strings.GetValueOrDefault(HitAbility) is not { Length: > 0 } spec || t.Race is CombatK.RaceUndead or CombatK.RaceConstruct) return;
        var p = spec.Split(':', StringSplitOptions.TrimEntries);
        if (p.Length < 4 || !int.TryParse(p[3], out int dc)) return;
        int which = Array.FindIndex(["Str", "Dex", "Con", "Int", "Wis", "Cha"], x => x.Equals(p[0], StringComparison.OrdinalIgnoreCase));
        if (which < 0) return;
        int amount = Dice(p[1]) is var (n, die) ? a.Dice.Roll(n, die) : int.TryParse(p[1], out int flat) ? flat : 0;
        int save = p[2].ToLowerInvariant() switch { "fort" or "fortitude" => NwRules.SaveFort, "reflex" => NwRules.SaveReflex, _ => NwRules.SaveWill };
        if (amount <= 0 || w.System<CombatSystem>().SavingThrow(t, save, dc, NwRules.SaveTypeAll, a.Attacker) != 0) return;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = a.Attacker.Id, SpellId = -1 };
        e.Ints[0] = which; e.Ints[1] = amount; e.Ints[2] = 1;
        w.System<EffectSystem>().Apply(e, k.Permanent, t, 0);
        ForkManeuvers.Tell(w, t, $"{p[0]} damage: {amount}.");
    }

    /// <summary>
    /// The prismatic golem's touch (OW_PRISM_TOUCH = the save DC, on the one that touches or is touched): a colour at random, d8: 1 red 5d6 fire,
    /// 2 orange 5d6 acid, 3 yellow 5d6 electricity, 4 green 10d6 (Fortitude halves), 5 blue 5d6 cold, 6 indigo permanent confusion (Will negates),
    /// 7 violet 5d6 sonic, 8 white 5d6 force. A colour of damage does no more to what is immune to it. Returns the colour (1 to 8).
    /// </summary>
    public static int Prism(World w, Creature golem, Creature victim, IDice dice)
    {
        int dc = golem.Locals.Ints.GetValueOrDefault(PrismTouch);
        if (dc <= 0 || victim.IsDead || !On(w)) return 0;
        var combat = w.System<CombatSystem>();
        int colour = dice.Roll(8);
        int[] kinds = [CombatK.DamageFire, CombatK.DamageAcid, CombatK.DamageElectrical, CombatK.DamageMagical, CombatK.DamageCold, 0, CombatK.DamageSonic, CombatK.DamageMagical];
        if (colour == 6)
        {
            if (combat.SavingThrow(victim, NwRules.SaveWill, dc, NwRules.SaveTypeMind, golem) == 0)
            {
                var k = EffectConstants.Of(w);
                w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_CONFUSED"], SubType = k.Supernatural, Creator = golem.Id, SpellId = -1 }, k.Permanent, victim, 0);
                ForkManeuvers.Tell(w, victim, "Indigo: you are confused for good.");
            }
            return colour;
        }
        int amount = dice.Roll(colour == 4 ? 10 : 5, 6);
        if (colour == 4 && combat.SavingThrow(victim, NwRules.SaveFort, dc, NwRules.SaveTypeAll, golem) != 0) amount /= 2;
        HitPoints.Damage(w, victim, golem.Id, amount, kinds[colour - 1]);
        return colour;
    }

    /// <summary>
    /// OW_BLIND_AURA on the golem, "20:8:2d4" (feet, most Hit Dice, rounds): a creature of so few Hit Dice that comes within that range is blinded for that many
    /// rounds, no save, once for each time it comes close (the prismatic golem's body of light).
    /// </summary>
    void Dazzle(Creature c)
    {
        if (c.Locals.Strings.GetValueOrDefault(BlindAura) is not { Length: > 0 } spec) return;
        var p = spec.Split(':', StringSplitOptions.TrimEntries);
        if (p.Length < 3 || !int.TryParse(p[0], out int feet) || !int.TryParse(p[1], out int maxHd) || Dice(p[2]) is not var (n, die)) return;
        var k = EffectConstants.Of(_w);
        var near = new HashSet<uint>();
        foreach (var o in c.Area!.Objects.OfType<Creature>())
        {
            if (o == c || o.IsDead || o.TotalLevel > maxHd || (o.Position - c.Position).Length() > feet * 0.3048f) continue;
            near.Add(o.Id);
            if (!_dazzled.Add((c.Id, o.Id))) continue;
            _w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_BLINDNESS"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 }, k.Temporary, o,
                _w.System<CombatSystem>().Dice.Roll(n, die) * Round);
        }
        _dazzled.RemoveWhere(d => d.Golem == c.Id && !near.Contains(d.Seen));
    }

    readonly HashSet<(uint Golem, uint Seen)> _dazzled = new();

    static (int, int)? Dice(string spec)
    {
        var p = spec.Trim().ToLowerInvariant().Split('d');
        return p.Length == 2 && int.TryParse(p[0], out int n) && int.TryParse(p[1], out int d) && n > 0 && d > 0 ? (n, d) : null;
    }

    /// <summary>The grapple damage check the golem won by <paramref name="margin"/>: 10 or more stuns a living victim for a round unless it passes Fortitude against OW_GARROTE.</summary>
    public static void Garrote(World w, Creature golem, Creature victim, int margin)
    {
        int dc = golem.Locals.Ints.GetValueOrDefault(GarroteLocal);
        if (margin < 10 || dc <= 0 || !On(w) || victim.IsDead) return;
        if (victim.Race is CombatK.RaceUndead or CombatK.RaceConstruct) return;
        if (w.System<CombatSystem>().SavingThrow(victim, NwRules.SaveFort, dc, NwRules.SaveTypeAll, golem) != 0) return;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Extraordinary, Creator = golem.Id }, k.Temporary, victim, Round);
        ForkManeuvers.Tell(w, victim, "The rope garrote stuns you.");
    }

    /// <summary>
    /// The rope golem falls into a heap (standard action, once a day, OW_DISASSEMBLE = 1): it cannot move or fight, heals 10 a round, and gets up (<see cref="Assemble"/>).
    /// Done, Not (cannot), Used (today's use is spent), Classic.
    /// </summary>
    public int Disassemble(Creature c)
    {
        if (!On(_w)) return Classic;
        if (c.IsDead || c.Locals.Ints.GetValueOrDefault(DisassembleLocal) == 0 || IsDisassembled(c)) return Not;
        long day = _w.Clock.TotalHours / 24 + 1;
        if (c.Locals.Ints.GetValueOrDefault(DisassembleDay) == day) return Used;
        c.Locals.Ints[DisassembleDay] = (int)day;
        c.Locals.Ints[Disassembled] = 1;
        var k = EffectConstants.Of(_w);
        var fx = _w.System<EffectSystem>();
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENEIMMOBILIZE"], SubType = k.Extraordinary, Creator = c.Id, Tag = HeapTag }, k.Permanent, c, 0);
        var heal = new Effect { Type = k.Regenerate, SubType = k.Extraordinary, Creator = c.Id, Tag = HeapTag };
        heal.Ints[0] = 10; heal.Floats[0] = World.HeartbeatInterval;
        fx.Apply(heal, k.Permanent, c, 0);
        return Done;
    }

    /// <summary>Back into its shape (a full-round action; the caller spends it). True when it was a heap.</summary>
    public bool Assemble(Creature c)
    {
        if (!IsDisassembled(c)) return false;
        c.Locals.Ints.Remove(Disassembled);
        _w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == HeapTag);
        return true;
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = Interval;
        if (!On(_w)) return;
        var combat = _w.System<CombatSystem>();
        foreach (var area in _w.Areas.ToArray())
            foreach (var c in area.Objects.OfType<Creature>().Where(x => x.Locals.Ints.GetValueOrDefault(Local) != 0 && !x.IsDead).ToArray())
                Act(combat, c);
    }

    void Act(CombatSystem combat, Creature c)
    {
        if (IsDisassembled(c)) { c.Actions.Clear(); return; }
        Dazzle(c);
        var target = _w.Get(combat.TargetOf(c)) as Creature;
        bool berserking = c.Locals.Ints.GetValueOrDefault(Berserking) != 0;
        if (target != null && !target.IsDead && c.Locals.Ints.GetValueOrDefault(Berserk) != 0 && !berserking)
        {
            // a percent more each round of the fight, counted by the second
            int pct = c.Locals.Ints.GetValueOrDefault(BerserkPercent);
            double next = c.Locals.Floats.GetValueOrDefault(BerserkPercent + "_AT");
            if (_w.Time >= next)
            {
                c.Locals.Floats[BerserkPercent + "_AT"] = (float)(_w.Time + Round);
                c.Locals.Ints[BerserkPercent] = ++pct;
                if (combat.Dice.Roll(100) <= pct) { c.Locals.Ints[Berserking] = 1; berserking = true; }
            }
        }
        if (berserking && (target == null || target.IsDead || target.Area != c.Area))
        {
            var near = c.Area?.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead).OrderBy(o => (o.Position - c.Position).LengthSquared()).FirstOrDefault();
            if (near != null && (near.Position - c.Position).Length() < 30f) { c.Actions.Insert(0, new AttackAction { Target = near.Id }); target = near; }
        }
        if (target == null || target.IsDead || target.Area != c.Area) return;
        float dist = (target.Position - c.Position).Length();
        if (c.Locals.Strings.GetValueOrDefault(AutoBreath) is { Length: > 0 } label && dist <= combat.BreathFeet(c, label) * 0.3048f)
            combat.Breath(c, label, target);
        if (c.Locals.Ints.GetValueOrDefault(RopeWhirl) != 0 && _w.Time >= c.Locals.Floats.GetValueOrDefault(RopeWhirl + "_AT"))
        {
            var near = c.Area!.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead && !_w.Factions.IsFriendOf(c, o) && (o.Position - c.Position).Length() <= TenFeet).ToList();
            if (near.Count > 0 && CombatSystem.CanAttack(c))
            {
                c.Locals.Floats[RopeWhirl + "_AT"] = (float)(_w.Time + (combat.Dice.Roll(4) * Round));
                foreach (var o in near) combat.FreeAttack(c, o);
            }
        }
    }
}
