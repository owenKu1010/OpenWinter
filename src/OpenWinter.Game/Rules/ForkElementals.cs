using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the elementals have beyond the stock rules (request 424; tabletop rules only: classic rules ignore every local below).
/// OW_IMM_SLEEP, OW_IMM_STUN (creature ints, 1): immune to sleep, to stunning; the same immunity an effect or an item gives, so
/// the effect stays off and the "Immune to Sleep." line shows. Constructs, undead, plants, oozes and elementals use them.
/// OW_MASTERY (creature string Air, Earth or Water) and OW_BULLRUSH_NO_AOO (1): see <see cref="SavantForm"/>, which holds the
/// masteries, the push and the bull rush checks for the elemental savant too.
/// OW_ONHIT_IGNITE (creature int, the Reflex DC; 1 = 10 + half the Hit Dice + Constitution modifier): a melee blow that deals
/// damage sets the target on fire (<see cref="ForkBurning.Ignite"/>) unless it saves; OW_DOUSE (1): such a blow puts the target's fire out and
/// dispels the magical fire on it: each spell with the Fire descriptor (prc_spells.2da) running on the target is dispelled on d20 + the
/// attacker's Hit Dice against 11 + that spell's caster level (a water elemental touching a magical fire source acts as Dispel Magic).
/// </summary>
public static class ForkElementals
{
    public const string ImmuneSleepLocal = "OW_IMM_SLEEP", ImmuneStunLocal = "OW_IMM_STUN", IgniteLocal = "OW_ONHIT_IGNITE", DouseLocal = "OW_DOUSE";
    public const int FireDescriptor = 0x400;

    /// <summary>The creature is immune to this IMMUNITY_TYPE_* because of its own OW_IMM_SLEEP or OW_IMM_STUN.</summary>
    public static bool Immune(World w, Creature c, int immunity)
    {
        if (c.Locals.Ints.Count == 0) return false;
        string local = immunity == NwRules.ImmunitySleep ? ImmuneSleepLocal : immunity == EffectConstants.Of(w)["IMMUNITY_TYPE_STUN"] ? ImmuneStunLocal : "";
        return local.Length > 0 && c.Locals.Ints.GetValueOrDefault(local) != 0 && ForkRaceGaps.Tabletop(w);
    }

    /// <summary>A douse blow's dispel: the spells with the Fire descriptor running on the target end on d20 + the attacker's Hit Dice against 11 + their caster level. Returns how many ended.</summary>
    public static int DouseMagicFire(World w, Creature att, Creature target)
    {
        if (target.Effects.Count == 0) return 0;
        int level = Math.Max(ForkMonsterClass.HitDice(w, att), att.TotalLevel);
        return w.System<EffectSystem>().DispelSpells(target, level, spell => (ForkDescriptorResistance.Descriptors(w, null, spell) & FireDescriptor) != 0);
    }

    /// <summary>A melee blow that dealt damage: OW_DOUSE puts the target's fire out, OW_ONHIT_IGNITE sets it on fire unless it makes a Reflex save.</summary>
    public static void OnHit(World w, AttackContext a, int dealt)
    {
        if (dealt <= 0 || a.Ranged || a.Target is not Creature t || t == a.Attacker || t.IsDead || !ForkRaceGaps.Tabletop(w)) return;
        var att = a.Attacker;
        ForkElemBound.Ignite(w, a, t);   // request 582: a burning weapon
        ForkElemBound.Struck(w, a, t);   // request 582: flaring armour
        if (att.Locals.Ints.Count == 0) return;
        var fire = w.System<ForkBurning>();
        if (att.Locals.Ints.GetValueOrDefault(DouseLocal) != 0)
        {
            fire.Extinguish(t);
            DouseMagicFire(w, att, t);
        }
        int dc = att.Locals.Ints.GetValueOrDefault(IgniteLocal);
        if (dc <= 0) return;
        if (dc == 1) dc = 10 + Math.Max(ForkMonsterClass.HitDice(w, att), att.TotalLevel) / 2 + CreatureRules.AbilityModifier(w, att, NwRules.AbilityCon);
        if (w.System<CombatSystem>().SavingThrow(t, NwRules.SaveReflex, dc, NwRules.SaveTypeFire, att) != 0) return;
        fire.Ignite(t, 1 + Random.Shared.Next(4), att);
    }
}

/// <summary>
/// Creatures on fire (request 424, tabletop rules only). A burning creature takes 1d6 fire damage every round (6 seconds) until its
/// rounds run out, it is put out (<see cref="Extinguish"/>: water, a douse blow, or a move action: <see cref="Douse"/>), or the fire
/// does it no harm (immune to fire). The creature int OW_BURNING is 1 while it burns (the engine writes it, scripts read it).
/// Request 714 (PHB alchemist's fire): a fire may have its own dice and a difficulty to put it out; with one above 0 that takes a
/// full-round action and a Reflex save (+2 for rolling on the ground), else a move action as before. One not played by anybody
/// tries by itself before the next round burns. A burning creature wears flames and a portrait icon.
/// </summary>
public sealed class ForkBurning : IWorldSystem
{
    public const string BurningLocal = "OW_BURNING";
    public const int Done = 1, NotApplicable = 0, NotBurning = 2, Failed = 3, NoMoveAction = -1, Classic = -5;
    public const float Round = 6f;
    public const string EffectTag = "OW_BURNING";
    const int Rolling = 2;

    sealed class Fire { public int Rounds, Dice = 1, Sides = 6, Dc; public double Next; public uint Source; public bool Tried; }

    readonly World _w;
    readonly Dictionary<uint, Fire> _fires = new();
    float _timer;

    public ForkBurning(World w) => _w = w;
    public int Order => 103;

    public bool IsBurning(Creature c) => _fires.ContainsKey(c.Id);

    /// <summary>Sets a creature on fire for this many rounds (one already burning keeps the longer). False for what cannot burn: the dead, a swimmer, classic rules.</summary>
    public bool Ignite(Creature c, int rounds, GameObject? source, int dice = 1, int sides = 6, int douseDc = 0)
    {
        if (c.IsDead || rounds <= 0 || !ForkRaceGaps.Tabletop(_w) || CreatureRules.IsSwimming(_w, c)) return false;
        dice = Math.Max(1, dice);
        sides = Math.Max(1, sides);
        if (_fires.TryGetValue(c.Id, out var fire))
        {
            fire.Rounds = Math.Max(fire.Rounds, rounds);
            if (dice * (sides + 1) > fire.Dice * (fire.Sides + 1)) (fire.Dice, fire.Sides) = (dice, sides);
            fire.Dc = Math.Max(fire.Dc, douseDc);
            return true;
        }
        _fires[c.Id] = new Fire { Rounds = rounds, Dice = dice, Sides = sides, Dc = Math.Max(0, douseDc), Next = _w.Time + Round, Source = source?.Id ?? GameObject.InvalidId };
        Mark(c, true);
        Show(c);
        Tell(c, "着火了！可以在环形菜单选“扑灭火焰”。");
        return true;
    }

    /// <summary>Puts the fire out. False when there was none.</summary>
    public bool Extinguish(Creature c)
    {
        if (!_fires.Remove(c.Id)) return false;
        Mark(c, false);
        Hide(c);
        Tell(c, "身上的火熄灭了。");
        return true;
    }

    /// <summary>
    /// A creature tries to put its own fire out: a move action, or for a fire with a difficulty a full-round action and a Reflex
    /// save with +2 for rolling. <see cref="Done"/>, <see cref="Failed"/>, <see cref="NotBurning"/>, <see cref="NoMoveAction"/> (the
    /// action is spent already) or <see cref="Classic"/>.
    /// </summary>
    public int Douse(Creature c)
    {
        if (!ForkRaceGaps.Tabletop(_w)) return Classic;
        if (!_fires.TryGetValue(c.Id, out var fire)) return NotBurning;
        if (!TurnEconomy.Spend(_w, c, fire.Dc > 0 ? TurnEconomy.FullRound : TurnEconomy.Move)) return NoMoveAction;
        if (fire.Dc > 0 && CreatureRules.RollSave(_w, c, NwRules.SaveReflex, fire.Dc - Rolling, NwRules.SaveTypeFire, _w.Get<Creature>(fire.Source)) == CreatureRules.SaveFailed)
        {
            Tell(c, "没能扑灭身上的火。");
            return Failed;
        }
        Extinguish(c);
        return Done;
    }

    static void Mark(Creature c, bool on)
    {
        if (on) c.Locals.Ints[BurningLocal] = 1;
        else c.Locals.Ints.Remove(BurningLocal);
        c.Locals.Touch(BurningLocal);
    }

    void Tell(Creature c, string text)
    {
        if (c.HasPlayer) _w.Output?.SendMessage(c, text);
        else if (_w.Get<Creature>(c.Master) is { HasPlayer: true } master) _w.Output?.SendMessage(master, $"{c.DisplayName(_w.Resources.Talk)}：{text}");
    }

    void Show(Creature c)
    {
        var k = EffectConstants.Of(_w);
        var effects = _w.System<EffectSystem>();
        var flames = new Effect { Type = k.VisualEffect, SubType = k.Extraordinary, Creator = c.Id, Tag = EffectTag };
        flames.Ints[0] = k["VFX_DUR_INFERNO_CHEST"];
        effects.Apply(flames, k.Permanent, c, 0);
        var table = _w.Resources.TwoDA("effecticons");
        for (int row = 1; row < table.RowCount; row++)
            if (table.Get(row, "Label").Equals("DAMAGE_IMMUNITY_FIRE_DECREASE", StringComparison.OrdinalIgnoreCase))
            {
                var icon = new Effect { Type = k.Icon, SubType = k.Extraordinary, Creator = c.Id, Tag = EffectTag };
                icon.Ints[0] = row;
                effects.Apply(icon, k.Permanent, c, 0);
                break;
            }
    }

    void Hide(Creature c) => _w.System<EffectSystem>().RemoveWhere(c, x => x.Tag == EffectTag);

    public void Step(float dt)
    {
        if (_fires.Count == 0) return;
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 0.25f;
        foreach (var (id, fire) in _fires.ToArray())
        {
            if (_w.Get(id) is not Creature c || c.IsDead || c.IsDestroyed || !ForkRaceGaps.Tabletop(_w))
            {
                _fires.Remove(id);
                if (_w.Get(id) is Creature gone) { Mark(gone, false); if (!gone.IsDestroyed) Hide(gone); }
                continue;
            }
            if (CreatureRules.IsSwimming(_w, c)) { Extinguish(c); continue; }
            // Nobody plays it: it tries once a round, before the fire bites again.
            if (!fire.Tried && !c.HasPlayer && _w.Time >= fire.Next - Round / 2 && !CombatVision.Helpless(c))
            {
                int tried = Douse(c);
                if (tried == Done) continue;
                fire.Tried = tried == Failed;
            }
            if (_w.Time < fire.Next) continue;
            fire.Next += Round;
            fire.Tried = false;
            int roll = 0;
            for (int i = 0; i < fire.Dice; i++) roll += 1 + Random.Shared.Next(fire.Sides);
            int dealt = HitPoints.Damage(_w, c, fire.Source, roll, CombatK.DamageFire);
            if (dealt <= 0 || --fire.Rounds <= 0) Extinguish(c);
        }
    }
}
