using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Abilities that go off on their own when a creature attacks, charges or flies over its foes (request 207; MM p.309
/// "Frightful Presence": a dragon's presence works when it attacks, charges or flies overhead). Rows of
/// <see cref="Table"/>: Feat and/or Race (who has it; either blank = anyone), Script (run with the creature as
/// OBJECT_SELF), When (bits: 1 attack, 2 charge, 4 flying over a foe), Cooldown (seconds before that row goes off again
/// for the same creature; blank = one round). A creature's own local string <see cref="ScriptLocal"/> (with
/// <see cref="WhenLocal"/>, blank = all three) works the same. While the script runs, the creature's local object
/// <see cref="TargetLocal"/> is the foe and its local int <see cref="EventLocal"/> is which of the three happened. Range,
/// saves and immunity are the script's. Tabletop rules only; under classic rules the ability stays one a player uses.
/// </summary>
public sealed class ForkOnAttackSystem : IWorldSystem
{
    public const string Table = "fork_onattack";
    /// <summary>Creature local string: a script of its own that goes off like a table row.</summary>
    public const string ScriptLocal = "OW_ONATTACK_SCRIPT";
    /// <summary>Creature local int: the When bits of <see cref="ScriptLocal"/> (0 = all).</summary>
    public const string WhenLocal = "OW_ONATTACK_WHEN";
    /// <summary>Creature local int: the cooldown of <see cref="ScriptLocal"/> in seconds (0 = a round).</summary>
    public const string CooldownLocal = "OW_ONATTACK_COOLDOWN";
    /// <summary>The creature's local object while the script runs: the foe.</summary>
    public const string TargetLocal = "OW_ONATTACK_TARGET";
    /// <summary>The creature's local int while the script runs: 1 attack, 2 charge, 4 flying over.</summary>
    public const string EventLocal = "OW_ONATTACK_EVENT";
    /// <summary>The creature's local int while a WhenHit script runs: the damage the blow dealt (request 533b).</summary>
    public const string DamageLocal = "OW_ONATTACK_DAMAGE";
    /// <summary>The creature's local ints while a WhenHit script runs (request 557-1): 1 when the blow was a critical hit, and which weapon struck: 1 main hand, 2 off hand, 3 and up its natural weapons in order (3 the first).</summary>
    public const string CritLocal = "OW_ONATTACK_CRIT", SlotLocal = "OW_ONATTACK_SLOT", KindLocal = "OW_ONATTACK_KIND";
    /// <summary>WhenHit (8, request 533b): a blow that hit and dealt damage; a row's empty When doesn't include it (WhenAll stays 7).</summary>
    public const int WhenAttack = 1, WhenCharge = 2, WhenFlyOver = 4, WhenHit = 8, WhenAll = 7;
    /// <summary>Request 685, a defender's row: struck in melee by a natural weapon or an unarmed strike. The target is the attacker, friend or foe; no cooldown unless the row gives one; the WhenHit ints are set.</summary>
    public const int WhenStruck = 16;
    /// <summary>
    /// Request 685, a defender's row: a confirmed critical hit landed on it, with any attack, also one it is immune to. As WhenStruck (any attacker, no cooldown of its own);
    /// <see cref="CritLocal"/> is 1 for a critical that counted, 2 for one its immunity turned into a plain hit; <see cref="DamageTypeLocal"/> is the physical damage type of the blow (1 bludgeoning, 2 piercing, 4 slashing).
    /// </summary>
    public const int WhenCritStruck = 32;
    public const string DamageTypeLocal = "OW_ONATTACK_DTYPE";
    /// <summary>Creature local int: whether its last blow that hit was a critical one (request 707), kept until its next hit.</summary>
    public const string LastCritLocal = "OW_LAST_HIT_CRIT";

    /// <summary>OW_GetLastHitWasCritical (push the attacker; pops 1 when its last hit was a critical hit).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "LastHitWasCritical")]
    static void LastCritCall(Nwnx.NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.Push(c?.Locals.Ints.GetValueOrDefault(LastCritLocal) ?? 0);
    }
    const float FlyOverScanSeconds = 0.5f, FlyOverMinHeight = 1f;

    readonly World _world;
    readonly Dictionary<(uint Creature, int Row), double> _ready = new();   // row -1 = the creature's own script
    float _scan;

    public ForkOnAttackSystem(World world) { _world = world; }
    public int Order => 58;

    /// <summary>The rows (and -1 for its own script) <paramref name="c"/> has for <paramref name="when"/>.</summary>
    IEnumerable<(int Row, string Script, float Cooldown)> Rows(Creature c, int when)
    {
        var t = _world.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string script = t.Get(r, "Script");
            if (script.Length == 0 && t.GetInt(r, "Fear", 0) != 1 || (t.GetInt(r, "When", WhenAll) & when) == 0) continue;   // request 416 (3): Fear 1 = the built-in Frightful Presence
            if (!t.IsEmpty(r, "Feat") && !CreatureRules.HasFeat(_world, c, t.GetInt(r, "Feat", -1), ignoreUses: true)) continue;
            if (!t.IsEmpty(r, "Race") && c.Race != t.GetInt(r, "Race", -1)) continue;
            yield return (r, script, t.GetFloat(r, "Cooldown", 0));
        }
        if (c.Locals.Strings.GetValueOrDefault(ScriptLocal) is { Length: > 0 } own)
        {
            int bits = c.Locals.Ints.GetValueOrDefault(WhenLocal);
            if (((bits == 0 ? WhenAll : bits) & when) != 0) yield return (-1, own, c.Locals.Ints.GetValueOrDefault(CooldownLocal));
        }
    }

    /// <summary>
    /// <paramref name="c"/> attacks, charges or flies over <paramref name="foe"/> (<paramref name="when"/> one of the
    /// When bits): each of its rows for that goes off unless it went off within its cooldown. How many ran.
    /// </summary>
    public int Trigger(Creature c, Creature? foe, int when, int dealt = 0, bool critical = false, int slot = 0, int damageType = 0, bool negated = false, string kind = "")
    {
        if (!ForkClassRules.Pnp(_world) || c.IsDead || c.IsDestroyed) return 0;
        if (foe != null && (foe == c || when is not (WhenStruck or WhenCritStruck) && !_world.Factions.IsEnemyOf(c, foe))) return 0;
        int ran = 0;
        if (when != WhenFlyOver && c.Equipment.Count > 0)
        {
            int n = 0;
            foreach (var (code, args) in ForkRelicEffects.Worn(_world, c).ToList())
            {
                if (!code.Equals("Fear", StringComparison.OrdinalIgnoreCase)) continue;
                var key = (c.Id, -1000 - n++);
                if (_ready.TryGetValue(key, out var at) && _world.GameTime < at) continue;
                _ready[key] = _world.GameTime + CombatSystem.RoundSeconds;
                int feet = args.Length > 0 && int.TryParse(args[0], out int f) && f > 0 ? f : 30;
                int fixedDc = args.Length > 1 && int.TryParse(args[1], out int d) && d > 0 ? d : 0;
                int fixedRounds = args.Length > 2 && int.TryParse(args[2], out int r) && r > 0 ? r : 0;
                Scare(c, feet * FeetToMetres, fixedDc > 0 ? fixedDc : 10 + c.TotalLevel / 2 + CreatureRules.AbilityModifier(_world, c, NwRules.AbilityCha), fixedRounds);
                ran++;
            }
        }
        foreach (var (row, script, cooldown) in Rows(c, when).ToList())
        {
            var key = (c.Id, row);
            if (script.Length > 0 && _world.Scripts == null) continue;
            if (_ready.TryGetValue(key, out var at) && _world.GameTime < at) continue;
            _ready[key] = _world.GameTime + (cooldown > 0 ? cooldown : when is WhenStruck or WhenCritStruck ? 0 : CombatSystem.RoundSeconds);
            if (script.Length == 0) { if (c.Locals.Ints.GetValueOrDefault(ForkRebirth.ProtoLocal) == 0) { FrightfulPresence(c, row); ran++; } continue; }   // request 731 (3)
            c.Locals.Objects[TargetLocal] = foe?.Id ?? GameObject.InvalidId;
            c.Locals.Ints[EventLocal] = when;
            if (when is WhenHit or WhenStruck or WhenCritStruck) { c.Locals.Ints[DamageLocal] = dealt; c.Locals.Ints[CritLocal] = critical ? 1 : negated ? 2 : 0; c.Locals.Ints[SlotLocal] = slot; c.Locals.Ints[DamageTypeLocal] = damageType; c.Locals.Strings[KindLocal] = kind; }
            _world.Scripts.Run(script, c.Id);
            c.Locals.Objects.Remove(TargetLocal);
            c.Locals.Ints.Remove(EventLocal);
            c.Locals.Ints.Remove(DamageLocal);
            c.Locals.Ints.Remove(CritLocal);
            c.Locals.Ints.Remove(SlotLocal);
            c.Locals.Ints.Remove(DamageTypeLocal);
            c.Locals.Strings.Remove(KindLocal);
            ran++;
        }
        return ran;
    }

    /// <summary>The seconds of game time a creature that was tested is safe from the same creature's presence: a day.</summary>
    const double FearImmuneSeconds = 24 * 3600;
    const float FeetToMetres = 0.3048f;
    readonly Dictionary<(uint Source, uint Target), double> _fearImmune = new();

    /// <summary>
    /// Request 416 (3), MM p.309 Frightful Presence as a table row (Fear 1, no Script): the enemies of <paramref name="c"/> within FearFeet (default 30)
    /// that have fewer Hit Dice than it make a Will save (DC 10 + half its levels in the class FearClass, else all its levels, + its Charisma modifier).
    /// A failure leaves one of 4 Hit Dice or fewer panicked (frightened) and a stronger one shaken (-2 on attacks, saves, skills and ability checks), for
    /// FearRounds (default 4d6) rounds; success or failure, that creature is safe from it for a day. The save is against fear, so fear immunity counts.
    /// </summary>
    /// <summary>The save DC of Frightful Presence for a table row: 10 + half the levels of FearClass (a prestige class's levels past 10 count half: request 226, 传奇外推), else all its levels, + its Charisma modifier.</summary>
    public int FrightDc(Creature c, int row)
    {
        var t = _world.Resources.TwoDA(Table);
        int level = t.GetInt(row, "FearClass", -1) is >= 0 and var cls && Progression.ForkClassExtend.DCLevel(_world, c, cls) is > 0 and var own ? own : c.TotalLevel;
        return 10 + level / 2 + CreatureRules.AbilityModifier(_world, c, NwRules.AbilityCha);
    }

    void FrightfulPresence(Creature c, int row)
    {
        if (c.Area == null) return;
        var t = _world.Resources.TwoDA(Table);
        float reach = (t.GetInt(row, "FearFeet", 30) is > 0 and var feet ? feet : 30) * FeetToMetres;
        Scare(c, reach, FrightDc(c, row), t.GetInt(row, "FearRounds", 0), t.GetInt(row, "FearBelow", 0));   // request 533b: FearBelow, a lich's aura takes those of fewer than 5 Hit Dice, whatever its own
    }

    void Scare(Creature c, float reach, int dc, int fixedRounds, int below = 0)
    {
        if (c.Area == null) return;
        var combat = _world.System<CombatSystem>();
        var near = new List<Creature>();
        c.Area.CreatureGrid.Near(c.Position, reach, near);
        foreach (var foe in near)
        {
            if (foe == c || foe.IsDead || foe.IsDestroyed || !_world.Factions.IsEnemyOf(c, foe) || (below > 0 ? foe.TotalLevel >= below : foe.TotalLevel >= c.TotalLevel)) continue;
            if (Vector3.Distance(c.Position, foe.Position) > reach) continue;
            var key = (c.Id, foe.Id);
            if (_fearImmune.TryGetValue(key, out var until) && _world.GameTime < until) continue;
            _fearImmune[key] = _world.GameTime + FearImmuneSeconds;
            if (combat.SavingThrow(foe, NwRules.SaveWill, dc, NwRules.SaveTypeFear, c) != 0) continue;
            int rounds = fixedRounds > 0 ? fixedRounds : combat.Dice.Roll(6) + combat.Dice.Roll(6) + combat.Dice.Roll(6) + combat.Dice.Roll(6);
            combat.Frighten(c, foe, rounds, panic: below > 0 || foe.TotalLevel <= 4);
        }
    }

    /// <summary>A flier passing over a foe:the foe stands under its body, and it flies at least a metre up.</summary>
    void FlyOvers()
    {
        var near = new List<Creature>();
        foreach (var o in _world.AllObjects.ToList())
        {
            if (o is not Creature c || c.Area == null || c.IsDead || CreatureRules.FlyHeight(c) < FlyOverMinHeight) continue;
            if (!Rows(c, WhenFlyOver).Any()) continue;
            float reach = 0.15f * Math.Max(1, c.Size);
            near.Clear();
            c.Area.CreatureGrid.Near(c.Position, reach + 0.6f, near);
            foreach (var foe in near)
            {
                if (foe == c || foe.IsDead || !_world.Factions.IsEnemyOf(c, foe)) continue;
                float apart = Vector2.Distance(new(c.Position.X, c.Position.Y), new(foe.Position.X, foe.Position.Y));
                if (apart > reach + 0.15f * Math.Max(1, foe.Size)) continue;
                Trigger(c, foe, WhenFlyOver);
                break;
            }
        }
    }

    public void Step(float dt)
    {
        if ((_scan -= dt) > 0) return;
        _scan = FlyOverScanSeconds;
        if (!ForkClassRules.Pnp(_world)) return;
        if (_ready.Count > 0)
            foreach (var key in _ready.Where(kv => kv.Value <= _world.GameTime).Select(kv => kv.Key).ToList()) _ready.Remove(key);
        FlyOvers();
    }
}
