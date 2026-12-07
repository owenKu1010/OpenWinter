using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Spell-like abilities a creature has for a while (a fork addition, request 214: Complete Psionic's planar embrace gives
/// the half-celestial or half-fiend template's spell-like abilities for its duration, Monster Manual p.144 and p.147).
/// A script grants a spell some uses for some seconds; they join the creature's special abilities list (the spellbook's
/// special abilities, casting, GetHasSpell, NWNX_Creature's list), ready, and are taken off when the time is up, whether
/// spent or not. Each grant is its own: granting the same spell again adds more uses with their own end. A source name
/// lets a script end its grants early (the power dispelled). Resting readies them as it readies every spell-like ability.
/// Not saved: the engine reads spell-like abilities from the creature's template at load, so a grant ends with a load.
/// Both rule sets.
/// <para>接口 242 (a Complete Psionic power that lets one teleport as a swift action every round of its duration): <see cref="GiveEachRound"/> grants uses that come back ready at the start
/// of every round (6 seconds from the grant) until the time is up, each used as a swift action (quickened: no casting
/// time, it takes the round's swift action under the turn rules, and it doesn't provoke). Spell-like abilities cost no
/// power points.</para>
/// <para>Request 656 (<see cref="GiveOnce"/>): one use that is gone once used (resting doesn't ready it again), and when its time is up what
/// the caster did with that spell ends too (effects of that spell made by the creature, on anyone).</para>
/// </summary>
public sealed class ForkTempSpellLike : IWorldSystem
{
    /// <summary>Statuses: 1 granted, 2 not a creature or nothing to grant (no such spell, no uses, no time).</summary>
    public const int Granted = 1, NotApplicable = 2;
    const float Interval = 0.5f;

    sealed record Grant(SpellAbility Ability, double EndsAt, string Source)
    {
        /// <summary>A per-round grant (接口 242): when it is next made ready; 0 for a plain grant.</summary>
        public double NextReady;
        /// <summary>Request 656: gone once used; its effects end with its time.</summary>
        public bool Once;
    }

    /// <summary>A round (seconds).</summary>
    public const float Round = 6f;

    readonly World _world;
    readonly Dictionary<uint, List<Grant>> _grants = new();
    float _wait;

    public ForkTempSpellLike(World world) { _world = world; }

    /// <summary>
    /// Gives <paramref name="c"/> <paramref name="uses"/> ready uses of <paramref name="spell"/> for
    /// <paramref name="seconds"/> at caster level <paramref name="casterLevel"/> (0 or less: its hit dice).
    /// </summary>
    public static int Give(World w, Creature c, int spell, int uses, float seconds, int casterLevel = 0, string source = "") =>
        Give(w, c, spell, uses, seconds, casterLevel, source, false);

    /// <summary>
    /// 接口 242: <paramref name="usesPerRound"/> uses of <paramref name="spell"/> each round for <paramref name="seconds"/>,
    /// ready again at the start of every round whether used or not, each a swift action.
    /// </summary>
    public static int GiveEachRound(World w, Creature c, int spell, int usesPerRound, float seconds, int casterLevel = 0, string source = "") =>
        Give(w, c, spell, usesPerRound, seconds, casterLevel, source, true);

    /// <summary>Request 656: one use of <paramref name="spell"/> within <paramref name="seconds"/>; used, it is gone; at the end what it did goes too.</summary>
    public static int GiveOnce(World w, Creature c, int spell, float seconds, int casterLevel = 0, string source = "")
    {
        int status = Give(w, c, spell, 1, seconds, casterLevel, source, false);
        if (status == Granted) w.System<ForkTempSpellLike>()._grants[c.Id][^1].Once = true;
        return status;
    }

    static int Give(World w, Creature c, int spell, int uses, float seconds, int casterLevel, string source, bool eachRound)
    {
        if (uses <= 0 || seconds <= 0 || !Spells.SpellTable.Exists(w, spell) || c.IsDestroyed) return NotApplicable;
        CreatureRules.EnsureInit(w, c);
        int level = casterLevel > 0 ? casterLevel : Math.Max(1, c.TotalLevel);
        var system = w.System<ForkTempSpellLike>();
        if (!system._grants.TryGetValue(c.Id, out var list)) system._grants[c.Id] = list = new();
        double ends = w.RuleTime + seconds;
        for (int i = 0; i < uses; i++)
        {
            var a = new SpellAbility { Spell = spell, CasterLevel = level, Ready = true, Swift = eachRound };
            c.SpellAbilities.Add(a);
            list.Add(new Grant(a, ends, source ?? "") { NextReady = eachRound ? w.RuleTime + Round : 0 });
        }
        return Granted;
    }

    /// <summary>Ends the creature's grants from <paramref name="source"/> now ("" ends all its grants); returns how many uses went.</summary>
    public static int End(World w, Creature c, string source) =>
        w.System<ForkTempSpellLike>().Take(c, g => string.IsNullOrEmpty(source) || g.Source == source);

    /// <summary>How many granted uses of <paramref name="spell"/> (-1: any) the creature holds, spent or not.</summary>
    public static int Count(World w, Creature c, int spell = -1) =>
        w.System<ForkTempSpellLike>()._grants.TryGetValue(c.Id, out var list) ? list.Count(g => spell < 0 || g.Ability.Spell == spell) : 0;

    /// <summary>Seconds left on the creature's longest grant of <paramref name="spell"/> (-1: any); 0 when none.</summary>
    public static float Remaining(World w, Creature c, int spell = -1) =>
        w.System<ForkTempSpellLike>()._grants.TryGetValue(c.Id, out var list) && list.Where(g => spell < 0 || g.Ability.Spell == spell).ToList() is { Count: > 0 } mine
            ? (float)Math.Max(0, mine.Max(g => g.EndsAt) - w.RuleTime) : 0f;

    int Take(Creature c, Func<Grant, bool> which)
    {
        if (!_grants.TryGetValue(c.Id, out var list)) return 0;
        var gone = list.Where(which).ToList();
        foreach (var g in gone) { list.Remove(g); c.SpellAbilities.Remove(g.Ability); }
        if (list.Count == 0) _grants.Remove(c.Id);
        return gone.Count;
    }

    void EndEffects(Creature caster, int spell)
    {
        var effects = _world.System<EffectSystem>();
        foreach (var o in _world.AllObjects.OfType<Creature>().ToList())
            foreach (var e in o.Effects.Where(e => e.SpellId == spell && e.Creator == caster.Id).ToList()) effects.Remove(o, e);
    }

    [Nwnx.NwnxFunc("OpenWinter", "TempOnce")]
    static void TempOnce(Nwnx.NwnxCall n)
    {
        string source = n.PopString();
        int level = n.PopInt();
        float seconds = n.PopFloat();
        int spell = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? GiveOnce(n.World, c, spell, seconds, level, source) : NotApplicable);
    }

    public void Step(float dt)
    {
        if (_grants.Count == 0 || (_wait += dt) < Interval) return;
        _wait = 0;
        double now = _world.RuleTime;
        foreach (uint id in _grants.Keys.ToList())
        {
            if (_world.Get<Creature>(id) is not { IsDestroyed: false } c) { _grants.Remove(id); continue; }
            // A creature whose list was read again (a load) no longer holds the grant's entries: nothing to take back.
            _grants[id].RemoveAll(g => !g.Once && !c.SpellAbilities.Contains(g.Ability));
            foreach (var g in _grants[id].Where(g => g.Once))
                if (!g.Ability.Ready) c.SpellAbilities.Remove(g.Ability);   // used: gone, but its time still runs
            foreach (var g in _grants[id].Where(g => g.Once && now >= g.EndsAt).ToList()) EndEffects(c, g.Ability.Spell);
            Take(c, g => now >= g.EndsAt);
            if (_grants.TryGetValue(id, out var still))
                foreach (var g in still)
                    if (g.NextReady > 0 && now >= g.NextReady)
                    {
                        g.Ability.Ready = true;
                        while (g.NextReady <= now) g.NextReady += Round;
                    }
            if (_grants.TryGetValue(id, out var left) && left.Count == 0) _grants.Remove(id);
        }
    }
}
