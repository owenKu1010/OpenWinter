using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 689 (PHB, Wish, "undo misfortune"): the d20 rolls of the last moments — attack rolls, critical confirmations
/// and saving throws — and rolling one of them again, the new result taking the old one's place. Nothing here is saved.
/// What can be put back or added: an attack's hit point damage (taken back, or dealt); the effects of a spell whose save
/// now succeeds, and half of its damage; for a save that now fails after damage was taken for half, the other half.
/// What cannot: anything on someone who has died, an attack's other riders (poison, on-hit properties), and whatever a
/// script would have done for a save that now fails with nothing to double. Spell resistance and the Will save of an
/// unwilling subject are the Wish script's to make before it calls this.
/// </summary>
public sealed class ForkRollLog : IWorldSystem
{
    public const int Attack = 1, Confirm = 2, Save = 3, Damage = 4;
    /// <summary>Answers of <see cref="Again"/>.</summary>
    public const int NoSuch = 0, Same = 1, Applied = 2, NotApplied = 3;
    /// <summary>How long a roll is kept, game seconds: a round, from the caster's turn before.</summary>
    public const double Kept = 12;
    /// <summary>Damage this soon after a save, from the same source and spell, is that save's.</summary>
    const double Follows = 1;

    public sealed class Entry
    {
        public int Id, Kind, Roll, Bonus, Dc, Spell = -1, SaveKind;
        public bool Success;
        public double Time;
        public uint Roller, Target = GameObject.InvalidId;
        /// <summary>Hit points the roller of a save lost to what it saved against.</summary>
        public int Damage;
        public AttackOutcome? Outcome;
    }

    readonly World _world;
    readonly List<Entry> _log = [];
    int _next;

    /// <summary>The die rolled again. Tests replace this.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public ForkRollLog(World world) => _world = world;

    public int Order => 100;

    public void Step(float dt)
    {
        if (_log.Count > 0) _log.RemoveAll(e => _world.GameTime - e.Time > Kept);
    }

    /// <summary>The rolls still kept, newest first.</summary>
    public IReadOnlyList<Entry> Recent() => _log.Where(e => _world.GameTime - e.Time <= Kept).Reverse().ToList();

    public Entry? Of(int id) => Recent().FirstOrDefault(e => e.Id == id);

    Entry Add(Entry e)
    {
        e.Id = ++_next;
        e.Time = _world.GameTime;
        _log.Add(e);
        ForkLuckFeats.Offer(_world, e);   // request 702
        return e;
    }

    /// <summary>An attack that has landed (or missed): its roll, and its confirmation when it threatened.</summary>
    internal void Attacked(AttackOutcome o)
    {
        // Request 743-4: the damage roll of a blow that hurt; Bonus keeps what all of it came to.
        if (o.Hit && o.Dealt > 0 && o.Damage is { } dealt)
            Add(new Entry { Kind = Damage, Roller = o.Context.Attacker.Id, Target = o.Context.Target.Id, Roll = dealt.WeaponRoll, Bonus = dealt.ByType.Values.Where(v => v > 0).Sum(), Success = true, Outcome = o });
        if (o.Roll is < 1 or > 20 || o.CoupDeGrace) return;
        var a = o.Context;
        Add(new Entry { Kind = Attack, Roller = a.Attacker.Id, Target = a.Target.Id, Roll = o.Roll, Bonus = o.AttackBonus, Dc = o.ArmorClass, Success = o.Hit, Outcome = o });
        if (o.Threat) Add(new Entry { Kind = Confirm, Roller = a.Attacker.Id, Target = a.Target.Id, Roll = o.ConfirmRoll, Bonus = o.AttackBonus, Dc = o.ArmorClass, Success = o.Critical, Outcome = o });
    }

    public void Saved(GameObject roller, GameObject? versus, int save, int roll, int bonus, int dc, bool success) =>
        Add(new Entry { Kind = Save, Roller = roller.Id, Target = versus?.Id ?? GameObject.InvalidId, SaveKind = save, Roll = roll, Bonus = bonus, Dc = dc, Success = success });

    /// <summary>Says which spell the roller's newest save was against.</summary>
    internal void Against(GameObject roller, int spell)
    {
        if (_log.LastOrDefault(e => e.Kind == Save && e.Roller == roller.Id && e.Time == _world.GameTime) is { } e) e.Spell = spell;
    }

    internal void Hurt(GameObject target, uint damager, int spell, int lost)
    {
        if (lost <= 0 || _log.Count == 0) return;
        if (_log.LastOrDefault(e => e.Kind == Save && e.Roller == target.Id && e.Target == damager && (spell < 0 || e.Spell == spell)
                && _world.GameTime - e.Time <= Follows) is { } save) save.Damage += lost;
    }

    /// <summary>Rolls entry <paramref name="id"/> again: <see cref="NoSuch"/>, <see cref="Same"/>, <see cref="Applied"/> or <see cref="NotApplied"/>.</summary>
    public int Again(int id)
    {
        if (Of(id) is not { } e || _world.Get(e.Roller) is not { IsDestroyed: false } roller) return NoSuch;
        return e.Kind == Save ? SaveAgain(e, roller) : e.Kind == Damage ? DamageAgain(e) : AttackAgain(e);
    }

    int SaveAgain(Entry e, GameObject roller)
    {
        e.Roll = Dice(20);
        bool now = e.Roll == 20 || e.Roll != 1 && e.Roll + e.Bonus >= e.Dc;
        if (now == e.Success) return Same;
        e.Success = now;
        if (HitPoints.IsDead(roller)) return NotApplied;
        if (now)
        {
            var effects = _world.System<EffectSystem>();
            var of = e.Spell < 0 ? [] : roller.Effects.Where(x => x.SpellId == e.Spell && x.Creator == e.Target).ToList();
            foreach (var x in of) effects.Remove(roller, x);
            int back = e.Damage / 2;
            if (back > 0) { HitPoints.Heal(_world, roller, back); e.Damage -= back; }
            return of.Count > 0 || back > 0 ? Applied : NotApplied;
        }
        if (e.Damage <= 0) return NotApplied;
        HitPoints.Damage(_world, roller, e.Target, new Dictionary<int, int> { [CombatK.DamageMagical] = e.Damage }, 20, ignoreReductions: true, spellId: e.Spell);
        e.Damage *= 2;
        return Applied;
    }

    /// <summary>Request 743-4: a weapon damage roll again: the difference is dealt or given back.</summary>
    int DamageAgain(Entry e)
    {
        var o = e.Outcome!;
        var a = o.Context;
        if (a.Target.IsDestroyed || HitPoints.IsDead(a.Target)) return NotApplied;
        var fresh = _world.System<CombatSystem>().Rules.Damage(a, o.Critical);
        int now = fresh.ByType.Values.Where(v => v > 0).Sum(), difference = now - e.Bonus;
        e.Roll = fresh.WeaponRoll;
        e.Bonus = now;
        if (difference == 0) return Same;
        if (difference > 0) HitPoints.Damage(_world, a.Target, e.Roller, new Dictionary<int, int> { [CombatK.DamageMagical] = difference }, 20, ignoreReductions: true);
        else HitPoints.Heal(_world, a.Target, Math.Min(-difference, o.Dealt));
        return Applied;
    }

    int AttackAgain(Entry e)
    {
        var o = e.Outcome!;
        var a = o.Context;
        if (a.Target.IsDestroyed) return NoSuch;
        var rules = _world.System<CombatSystem>().Rules;
        bool hit = o.Hit, critical = o.Critical;
        int Confirms() => o.ConfirmRoll = Dice(20);
        if (e.Kind == Attack)
        {
            o.Roll = e.Roll = Dice(20);
            hit = o.Roll == 20 || o.Roll != 1 && o.Roll + o.AttackBonus >= o.ArmorClass;
            critical = false;
            o.Threat = false;
            if (hit && !a.NoCritical && rules is CreatureCombatRules creature && o.Roll >= creature.Critical(a).Threat)
            {
                o.Threat = true;
                critical = (Confirms() == 20 || o.ConfirmRoll + o.AttackBonus >= o.ArmorClass) && !rules.IsCriticalImmune(a);
            }
            e.Success = hit;
        }
        else
        {
            e.Roll = Confirms();
            critical = (e.Roll == 20 || e.Roll + o.AttackBonus >= o.ArmorClass) && !rules.IsCriticalImmune(a);
            e.Success = critical;
        }
        if (hit == o.Hit && critical == o.Critical) return Same;
        if (HitPoints.IsDead(a.Target)) return NotApplied;
        if (o.Hit && o.Dealt > 0) HitPoints.Heal(_world, a.Target, o.Dealt);
        o.Hit = hit;
        o.Critical = critical;
        o.Dealt = 0;
        o.Damage = null;
        if (hit)
        {
            o.Damage = rules.Damage(a, critical);
            o.Dealt = HitPoints.Damage(_world, a.Target, a.Attacker.Id, o.Damage.ByType, o.Damage.Power, ignoreReductions: false, ranged: a.Ranged, combat: true,
                unresisted: o.Damage.Unresisted, traits: o.Damage.Traits);
            o.Killed = HitPoints.IsDead(a.Target);
        }
        return Applied;
    }

    // ------------------------------------------------------------------ script calls

    /// <summary>RollCount: pops how many rolls are kept.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RollCount")]
    static void CountCall(Nwnx.NwnxCall n) => n.Push(n.World.System<ForkRollLog>().Recent().Count);

    /// <summary>RollId (push the index, 0 the newest): pops the roll's id, 0 none.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RollId")]
    static void IdCall(Nwnx.NwnxCall n)
    {
        int index = n.PopInt();
        var recent = n.World.System<ForkRollLog>().Recent();
        n.Push(index >= 0 && index < recent.Count ? recent[index].Id : 0);
    }

    /// <summary>RollInt (push the id, the field): kind, roll, bonus, dc, success, spell, save, age (whole seconds); -1 none.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RollInt")]
    static void IntCall(Nwnx.NwnxCall n)
    {
        string field = n.PopString();
        var e = n.World.System<ForkRollLog>().Of(n.PopInt());
        n.Push(e == null ? -1 : field.ToLowerInvariant() switch
        {
            "kind" => e.Kind, "roll" => e.Roll, "bonus" => e.Bonus, "dc" => e.Dc, "success" => e.Success ? 1 : 0, "spell" => e.Spell,
            "save" => e.SaveKind, "age" => (int)(n.World.GameTime - e.Time), _ => -1,
        });
    }

    /// <summary>RollObject (push the id, 0 who rolled or 1 whom against): pops the object.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RollObject")]
    static void ObjectCall(Nwnx.NwnxCall n)
    {
        int which = n.PopInt();
        var e = n.World.System<ForkRollLog>().Of(n.PopInt());
        n.PushObject(e == null ? GameObject.InvalidId : which == 0 ? e.Roller : e.Target);
    }

    /// <summary>RollAgain (push the id): pops 0 no such roll, 1 the same result, 2 changed and applied, 3 changed, nothing could be applied.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RollAgain")]
    static void AgainCall(Nwnx.NwnxCall n) => n.Push(n.World.System<ForkRollLog>().Again(n.PopInt()));
}
