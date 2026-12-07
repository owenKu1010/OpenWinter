using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// The metamagic that changes what a cast does rather than what slot it takes (Complete Arcane, a fork addition; off under the classic rules):
/// Chain, Twin, Repeat, Split Ray, Delay and Energy Substitution. The spell's own script is run once for each time the spell takes effect;
/// what is different each time is who it is aimed at, when it runs and how the damage it deals is changed (<see cref="AdjustDamage"/>).
/// </summary>
public sealed partial class SpellSystem
{
    const float ThirtyFeet = 9.144f, RoundSeconds = 6f;

    // What the next impact script is run with (set by the orchestration just before RunImpactOnce, which turns it into an <see cref="ImpactCtx"/>).
    /// <summary>The damage type Energy Substitution puts in place of an energy type (0: none).</summary>
    public int EnergyOverride;
    /// <summary>With <see cref="EnergyOverride"/>: only this creature's damage is changed (0: everyone's); Eldritch Spellweave.</summary>
    public uint EnergyOnly;
    /// <summary>A chained spell's secondary target is being hit (<see cref="ChainTarget"/>): damage is halved, and halved again if it saves. <see cref="ChainDc"/> is the save DC.</summary>
    public bool ChainSecondary;
    public int ChainDc;
    public uint ChainTarget;
    /// <summary>A script just dealt damage (a chained spell's secondaries save against the same DC then, four less otherwise).</summary>
    public bool DamageSeen;

    /// <summary>
    /// How a spell cast changes the damage and healing its script applies: scripts apply them after a delay (a missile's flight), so this stays
    /// in force, for the caster and the spell, for <see cref="ContextSeconds"/> after the script returns. What the script leaves behind (effects it made,
    /// commands it delayed, areas of effect, placeables) keeps it for as long as it lasts (<see cref="CastBehind"/>).
    /// </summary>
    public sealed class ImpactCtx
    {
        public uint Creator, Target;       // Target: only this creature (a chained secondary); 0 for anyone
        public int Spell, Energy, ChainDc;
        public bool Empower, Chain, Critical;
        public uint EnergyOnly;            // request 624: the swap is for this creature only (0: all)
        public int Exalted;                // request 566: 1 Consecrate Spell, 2 Purify Spell
        public int IgnoreResist;           // request 768: points of energy resistance this cast passes
        public bool? Saved;
        public double Until;
        /// <summary>What the engine multiplies this cast's durations by (Extend Spell it does itself); 1: nothing.</summary>
        public float Longer = 1f;
        /// <summary>The impact script has returned and what it applied is stretched already: only what comes later still is to be.</summary>
        public bool Returned;
    }
    public const double ContextSeconds = 12;
    readonly List<ImpactCtx> _ctx = new();
    ImpactCtx? _running;                   // the cast whose impact script is running

    /// <summary>The spell the creature is casting right now (its impact script is running), or -1.</summary>
    public int RunningSpell(uint creator) => _running is { } now && now.Creator == creator ? now.Spell : -1;

    public ImpactCtx? PushContext(uint creator, int spell, bool empower, bool critical = false, int exalted = 0, int ignoreResist = 0, float longer = 1f)
    {
        // A spell that starts over replaces what its last cast left, arcs included, even with nothing to put in place; an arc only its own.
        _ctx.RemoveAll(c => c.Until <= _world.Time || (c.Creator == creator && c.Spell == spell && (!ChainSecondary || c.Target == ChainTarget)));
        if (!empower && !critical && exalted == 0 && ignoreResist == 0 && longer <= 1f && EnergyOverride == 0 && !ChainSecondary) return null;
        var made = new ImpactCtx { Creator = creator, Spell = spell, Empower = empower, Critical = critical, Exalted = exalted, IgnoreResist = ignoreResist, Energy = EnergyOverride, EnergyOnly = EnergyOnly, Chain = ChainSecondary, ChainDc = ChainDc, Target = ChainSecondary ? ChainTarget : 0, Until = _world.Time + ContextSeconds, Longer = longer };
        _ctx.Add(made);
        return made;
    }

    /// <summary>The cast the running script acts for: its own impact, or what that left behind (an area of effect without one is a plain cast, not a later one).</summary>
    internal static ImpactCtx? CastBehind(Call c) => c.Self switch
    {
        AreaOfEffect aoe => aoe.Cast ?? new ImpactCtx { Creator = aoe.Creator, Spell = aoe.SpellId },
        Placeable { Cast: { } left } => left,
        _ when c.Event.Values.TryGetValue(ScriptHost.CastKey, out var v) && v is ImpactCtx stored => stored,
        _ => c.World.System<SpellSystem>()._running is { } now && c.Event.Values.ContainsKey("SpellId") && now.Creator == c.SelfId && now.Spell == c.Event.Int("SpellId") ? now : null,
    };

    /// <summary>The energy resistance the damage effect being applied passes (request 768 (1)); 0 outside one.</summary>
    public int ResistPassing;

    /// <summary>What the cast behind a damage effect passes: its own impact or what that left behind.</summary>
    public int ResistPassedBy(Effect e, GameObject target) => e.SpellId >= 0 ? ContextFor(e, target)?.IgnoreResist ?? 0 : 0;

    ImpactCtx? ContextFor(Effect e, GameObject target) => e.Cast ?? ContextFor(e.Creator, e.SpellId, target.Id);

    ImpactCtx? ContextFor(uint creator, int spell, uint target) =>
        _ctx.LastOrDefault(c => c.Until > _world.Time && c.Creator == creator && c.Spell == spell && c.Target == target)
        ?? _ctx.LastOrDefault(c => c.Until > _world.Time && c.Creator == creator && c.Spell == spell && c.Target == 0);

    /// <summary>The damage type Energy Substitution puts in the creature's spell whose script is running (0: none).</summary>
    public int RunningEnergy(uint creator, int spell) => EnergyOverride != 0 && _ctx.Any(c => c.Until > _world.Time && c.Creator == creator && c.Spell == spell && c.Energy == EnergyOverride) ? EnergyOverride : 0;

    /// <summary>The damage type Energy Substitution gives the spell the running script belongs to: its impact, or what that left behind (0: none).</summary>
    public int EnergyInForce => EnergyOverride != 0 ? EnergyOverride
        : _world.Scripts?.CurrentEvent.Values.TryGetValue(ScriptHost.SwapKey, out var v) == true && v is ValueTuple<uint, int> swap ? swap.Item2 : 0;

    const string SwapLocal = "OW_ENERGY_SWAP";

    /// <summary>A placeable made within an energy-substituted spell (a glyph of warding) keeps the swap, with its other locals, for what it does later.</summary>
    internal static void MarkSubstituted(GameObject o, uint caster, int energy)
    {
        o.Locals.Ints[SwapLocal] = energy;
        o.Locals.Objects[SwapLocal] = caster;
    }

    internal static (uint Caster, int Energy)? Substituted(GameObject? o) => o is Placeable && o.Locals.Ints.TryGetValue(SwapLocal, out int energy) && energy != 0
        ? (o.Locals.Objects.GetValueOrDefault(SwapLocal, GameObject.InvalidId), energy) : null;

    /// <summary>Called for each damage effect a script applies: Energy Substitution changes the energy type, a chained secondary takes half, Empower done by the engine adds half again.</summary>
    public Effect AdjustDamage(Effect e, GameObject target)
    {
        DamageSeen = true;
        e = ForkMinimizeNext.Adjust(_world, e, target);   // 接口 236: the target's dice at their minimum
        e = ForkEnergyDice.Adjust(_world, e, target);   // 接口 224: Energy Manipulation's dice
        // Spell turning in part: this one takes its share, the other party the rest.
        if (_shares.Count != 0 && _shares.FindIndex(s => s.Until > _world.Time && s.Creator == e.Creator && s.Spell == e.SpellId && s.Target == target.Id) is >= 0 and var at)
        {
            var share = _shares[at];
            int all = e.Ints[0];
            e = e.Clone();
            e.Ints[0] = (int)(all * share.Share);
            if (all - e.Ints[0] > 0 && _world.Get(share.Other) is { } other)
            {
                var rest = e.Clone();
                rest.Ints[0] = all - e.Ints[0];
                _world.After(0, () => { if (!other.IsDestroyed) _world.System<EffectSystem>().Apply(rest, EffectConstants.Of(_world).Instant, other, 0); }, persist: false);
            }
        }
        if (e.SpellId >= 0 && ForkTemplates.BreathPercent(_world, _world.Get(e.Creator), e.SpellId) is var breath and not 100) { e = e.Clone(); e.Ints[0] = Math.Max(1, e.Ints[0] * breath / 100); }   // request 663
        // Nonlethal Substitution: a spell's energy damage counts as nonlethal (marked here, counted when it lands).
        if (e.SpellId >= 0 && ForkMetaMagic.IsEnergyDamage(e.Ints[1]) && ForkMetaMagic.CastsNonlethal(_world, _world.Get(e.Creator)))
        {
            e = e.Clone();
            e.Tag = Rules.Nonlethal.DamageTag;
        }
        if (ForkRaceWords.CureOrInflict(_world, _world.Get(e.Creator), e.SpellId, heal: false) is > 0 and var harm) { e = e.Clone(); e.Ints[0] += harm; }
        // Smiting Spell and the like: more damage on the next damaging spell, once on each target.
        if (Rules.ForkNextSpellDamage.Extra(_world, e.Creator, e.SpellId, target.Id, ContextSeconds) is > 0 and var smite) { e = e.Clone(); e.Ints[0] += smite; }
        if (Rules.ForkSpellEnergyBonus.Extra(_world, e.Creator, e.SpellId, target.Id, e.Ints[1], ContextSeconds) is > 0 and var imix) { e = e.Clone(); e.Ints[0] += imix; }   // request 734
        if (Combat.ThrallGrazztRules.Extra(_world, e.Creator, e.SpellId, target, ContextSeconds) is > 0 and var betrayal) { e = e.Clone(); e.Ints[0] += betrayal; }   // Spell Betrayal and Spell Strike
        var ctx = ContextFor(e, target);
        if (ctx is { Exalted: > 0 }) e = ExaltedDamage(e, target, ctx.Exalted);
        if (ctx == null)
        {
            // Made by a command the spell's script delayed, or long after the cast: it has only the swap.
            if (e.SwapEnergy <= 0 || !ForkMetaMagic.IsEnergyDamage(e.Ints[1])) return e;
            e = e.Clone();
            e.Ints[1] = e.SwapEnergy;
            return e;
        }
        int energy = e.SwapEnergy != 0 ? Math.Max(0, e.SwapEnergy) : ctx.Energy;                  // -1: made by an area of effect without it
        if (ctx.EnergyOnly != 0 && ctx.EnergyOnly != target.Id) energy = 0;
        bool swap = energy != 0 && ForkMetaMagic.IsEnergyDamage(e.Ints[1]) && e.Ints[1] != energy;
        bool arc = ctx.Chain && ctx.Target == target.Id;
        if (!swap && !arc && !ctx.Empower && !ctx.Critical) return e;
        var copy = e.Clone();
        if (swap) copy.Ints[1] = energy;
        if (ctx.Empower) copy.Ints[0] += EmpowerShare(copy.Ints[0]);
        if (ctx.Critical) copy.Ints[0] *= 2;
        if (arc)
        {
            copy.Ints[0] /= 2;
            // One Reflex save for the whole spell on each secondary target: a success halves it again.
            if (ctx.Saved == null)
            {
                var caster = _world.Get(e.Creator);
                int result = CreatureRules.RollSpellSave(_world, target, NwRules.SaveReflex, ctx.ChainDc, NwRules.SaveTypeAll, caster, e.SpellId);
                ctx.Saved = result != CreatureRules.SaveFailed;
            }
            if (ctx.Saved == true) copy.Ints[0] /= 2;
        }
        return copy;
    }

    /// <summary>
    /// Request 566. Consecrate Spell: half of the damage (rounded down) is divine (a second damage effect of the divine type, which energy
    /// resistance and immunity don't cover). Purify Spell: a good target takes none, a neutral one half (a save that halves it makes it a
    /// quarter), an evil outsider more: the dice one step up, the d6 to d8 step that takes 7d6 to 7d8, as the damage is all that is seen here.
    /// </summary>
    Effect ExaltedDamage(Effect e, GameObject target, int kind)
    {
        if (e.Ints[0] <= 0 || ForkMetaMagic.Classic(_world)) return e;
        if (kind == 1)
        {
            if (e.Ints[1] == Combat.CombatK.DamageDivine || e.Ints[0] / 2 <= 0) return e;
            var rest = e.Clone();
            rest.Ints[0] = e.Ints[0] / 2;
            rest.Ints[1] = Combat.CombatK.DamageDivine;
            var main = e.Clone();
            main.Ints[0] -= rest.Ints[0];
            _world.After(0, () => { if (!target.IsDestroyed) _world.System<EffectSystem>().Apply(rest, EffectConstants.Of(_world).Instant, target, 0); }, persist: false);
            return main;
        }
        if (kind != 2 || target is not Creature t) return e;
        var copy = e.Clone();
        switch (CreatureRules.GoodEvil(t.GoodEvil))
        {
            case NwRules.AlignGood: copy.Ints[0] = 0; break;
            case NwRules.AlignNeutral: copy.Ints[0] = (copy.Ints[0] + 1) / 2; break;
            default:
                if (t.IsRace(20)) copy.Ints[0] = (copy.Ints[0] * 9 + 3) / 7;   // RACIAL_TYPE_OUTSIDER
                break;
        }
        return copy;
    }

    /// <summary>
    /// Runs the spell, once for each time its metamagic makes it take effect (see the class summary). Several can be on one spell: a Delay waits before
    /// everything, a Repeat does it all again next round; each time, Twin fires twice, Split Ray fires one more ray (<see cref="ForkRays"/>) at another target and Chain arcs
    /// from the first target; Energy Substitution changes the damage throughout.
    /// </summary>
    /// <param name="power">The script is a psionic power's own (<paramref name="impactScript"/>): its metapsionics are staged like a spell's.</param>
    public void RunImpact(GameObject caster, SpellCastInfo info, Item? item = null, string? impactScript = null, bool power = false)
    {
        int meta = info.MetaMagic;
        string? own = power ? impactScript : null;
        // Elemental Specialty: a savant's own spells deal the savant's energy, whatever the spell or its metamagic says.
        int savant = item == null && impactScript == null && info.FeatId < 0 ? Combat.SavantRules.SpellEnergy(_world, caster) : 0;
        if (impactScript != null && !power || info.FeatId >= 0 || caster is not Creature || !ForkMetaMagic.IsStaged(meta) || ForkMetaMagic.Classic(_world))
        {
            int outer = EnergyOverride;
            if (savant != 0) EnergyOverride = savant;
            try
            {
                if (impactScript != null) RunImpactOnce(caster, info, item, impactScript);
                else Volley(caster, info, item, 0);
            }
            finally { EnergyOverride = outer; }
            return;
        }
        int flags = ForkMetaMagic.Base(meta);
        var origin = _world.Get(info.Target)?.Position ?? info.TargetLocation.Position;
        void Cast()
        {
            if (_world.Get(caster.Id) is not Creature { IsDestroyed: false } c) return;
            int outerEnergy = EnergyOverride;
            if ((flags & ForkMetaMagic.EnergySub) != 0) EnergyOverride = ForkMetaMagic.EnergyDamageType(ForkMetaMagic.EnergyOf(meta));
            if (savant != 0) EnergyOverride = savant;
            try
            {
                DamageSeen = false;
                int extra = (flags & ForkMetaMagic.SplitRay) != 0 ? 1 : 0;
                Volley(c, info.Copy(), item, extra, own);   // a wand's or staff's trigger metamagic is staged like a slot's
                bool damaging = DamageSeen;
                if ((flags & ForkMetaMagic.Twin) != 0) Volley(c, info.Copy(), item, extra, own);
                if ((flags & ForkMetaMagic.Chain) != 0) Chain(c, info, damaging, own);
            }
            finally { EnergyOverride = outerEnergy; }
        }
        void CastAndRepeat()
        {
            Cast();
            if ((flags & ForkMetaMagic.Repeat) == 0) return;
            _world.After(RoundSeconds, () =>
            {
                // Aimed at the same spot, and at the same target only if it is still within 30 feet of where it was.
                var t = _world.Get(info.Target);
                if (info.Target != GameObject.InvalidId && (t == null || t.IsDestroyed || Vector3.Distance(t.Position, origin) > ThirtyFeet)) return;
                Cast();
            });
        }
        if ((flags & ForkMetaMagic.Delay) == 0)
        {
            CastAndRepeat();
            return;
        }
        float wait = ForkMetaMagic.DelayBy(meta) * RoundSeconds;
        var from = caster.Position;
        var (holder, mark) = MarkDelayed(caster, info, wait);
        _world.After(wait, () =>
        {
            // Dispelled while it waited, or its holder is gone.
            if (holder.IsDestroyed || !holder.Effects.Any(e => e.Tag == mark)) return;
            _world.System<EffectSystem>().RemoveWhere(holder, e => e.Tag == mark);
            // The spell fails if what was true when it was cast no longer can be: a ranged spell's target out of range.
            float range = CastRange(caster, info);
            if (info.Target != GameObject.InvalidId && info.Target != caster.Id && range > SpellTable.TouchRange
                && (_world.Get(info.Target) is not { IsDestroyed: false } aimed || Vector3.Distance(aimed.Position, from) > range + 1f)) return;
            CastAndRepeat();
        });
    }

    long _delays;

    /// <summary>How far this cast reaches: the caster's own range for the spell, doubled by Enlarge Spell.</summary>
    float CastRange(GameObject caster, SpellCastInfo info) =>
        SpellTable.Range(_world, info.SpellId, caster, info.CasterLevel) * ((info.MetaMagic & ForkMetaMagic.Enlarge) != 0 ? 2f : 1f);

    /// <summary>
    /// A delayed spell shows as a magical effect on its target (on the caster when it is aimed at a place), so Dispel
    /// Magic can end it before it goes off.
    /// </summary>
    (GameObject Holder, string Mark) MarkDelayed(GameObject caster, SpellCastInfo info, float wait)
    {
        var holder = _world.Get(info.Target) is Creature t ? t : caster;
        var k = EffectConstants.Of(_world);
        string mark = $"ZH_DELAY_{++_delays}";
        var effect = new Effect
        {
            Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = caster.Id, SpellId = info.SpellId,
            CasterLevel = info.CasterLevel, Tag = mark,
        };
        _world.System<EffectSystem>().Apply(effect, k.Temporary, holder, wait + RoundSeconds);
        return (holder, mark);
    }

    /// <summary>The creatures a chained spell arcs to: within 30 feet of the first target, up to the caster's level (20 at most), enemies for a harmful spell and the rest for a helpful one. The arcs follow a moment later, once the first target's damage has landed (a missile takes time), so it is known whether the spell does damage.</summary>
    void Chain(Creature caster, SpellCastInfo info, bool damagingNow, string? script = null)
    {
        if (_world.Get(info.Target) is not Creature primary || primary.Area == null) return;
        bool hostile = SpellTable.Hostile(_world, info.SpellId);
        var next = primary.Area.Objects.OfType<Creature>()
            .Where(o => o != caster && o != primary && !o.IsDead && Vector3.Distance(o.Position, primary.Position) <= ThirtyFeet && _world.Factions.IsEnemyOf(o, caster) == hostile)
            .OrderBy(o => Vector3.Distance(o.Position, primary.Position)).Take(Math.Clamp(info.CasterLevel, 1, 20)).Select(o => o.Id).ToList();
        if (next.Count == 0) return;
        int energy = EnergyOverride;
        _world.AfterAction(ChainDelaySeconds, () =>
        {
            if (_world.Get(caster.Id) is not Creature { IsDestroyed: false } c) return;
            bool damaging = damagingNow || DamageSeen;
            c.LastSpell = info;
            int dc = CreatureRules.SpellSaveDC(_world, c);
            foreach (uint id in next)
            {
                if (_world.Get(id) is not Creature { IsDead: false } target) continue;
                var copy = Retarget(c, info, target);
                copy.SaveDC = damaging ? dc : dc - 4;        // without damage the arcs are harder to resist by four less
                ChainSecondary = true; ChainDc = copy.SaveDC; ChainTarget = target.Id;
                EnergyOverride = energy;
                try { RunImpactOnce(c, copy, null, script); }
                finally { ChainSecondary = false; ChainDc = 0; ChainTarget = 0; EnergyOverride = 0; }
            }
        });
    }

    /// <summary>A negative level a ray of <see cref="ForkRays"/> puts on its target: two for one on a critical hit.</summary>
    internal void AdjustNegativeLevel(Effect e, GameObject target) { if (ContextFor(e, target) is { Critical: true }) e.Ints[0] *= 2; }

    public const float ChainDelaySeconds = 1.5f;

    /// <summary>Called for each heal effect a script applies: the engine's share of Empower.</summary>
    public Effect AdjustHeal(Effect e, GameObject target)
    {
        e = ForkMinimizeNext.Adjust(_world, e, target);   // 接口 236
        if (ForkRaceWords.CureOrInflict(_world, _world.Get(e.Creator), e.SpellId, heal: true) is > 0 and var more) { e = e.Clone(); e.Ints[0] += more; }
        var ctx = ContextFor(e, target);
        if (ctx is not { Empower: true }) return e;
        var copy = e.Clone();
        copy.Ints[0] += EmpowerShare(copy.Ints[0]);
        return copy;
    }

    /// <summary>
    /// The engine only empowers a spell whose script was shown Maximize (<see cref="ForkMetaMagic.EngineEmpowers"/>).
    /// By the book that adds half of a normally rolled result, not half of the maximum.
    /// </summary>
    // ponytail: the script never rolls the normal result, so it is rolled here as one die from a sixth of the maximum to
    // the maximum (the d6 average; fixed bonuses are scaled with it). Exact needs the scripts to report their dice.
    int EmpowerShare(int maximum)
    {
        if (maximum <= 0 || !Combat.ForkClassRules.Pnp(_world)) return maximum / 2;
        int low = (maximum + 5) / 6;
        return (low - 1 + _world.System<Combat.CombatSystem>().Dice.Roll(maximum - low + 1)) / 2;
    }

    SpellCastInfo Retarget(GameObject caster, SpellCastInfo info, GameObject? target)
    {
        var copy = info.Copy();
        if (target != null) { copy.Target = target.Id; copy.TargetLocation = TargetLocationOf(target); }
        return copy;
    }

    /// <summary>The other ray of Split Ray: someone else within 30 feet of the first target (an enemy if the spell is harmful), else the same one.</summary>
    GameObject? OtherTarget(Creature caster, SpellCastInfo info)
    {
        if (_world.Get(info.Target) is not Creature first || first.Area == null) return _world.Get(info.Target);
        bool hostile = SpellTable.Hostile(_world, info.SpellId);
        return first.Area.Objects.OfType<Creature>()
            .Where(o => o != caster && o != first && !o.IsDead && Vector3.Distance(o.Position, first.Position) <= ThirtyFeet && _world.Factions.IsEnemyOf(o, caster) == hostile)
            .OrderBy(o => Vector3.Distance(o.Position, first.Position)).FirstOrDefault() ?? first;
    }
}
