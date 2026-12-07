using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Abilities a feat gives for as long as it is held (a fork addition, request 120): fork_passive.2da, columns Feat,
/// Script and Pnp (1 only under the tabletop rules, 2 only under the classic ones, **** under both). The engine runs
/// the row's script on a creature holding the feat whenever what the script gave may be gone: when the creature comes
/// into the world (a join, a load, a spawn), gains the feat, changes level, finishes a rest, comes back from death,
/// leaves a polymorph, changes its patron deity, or the rules change under it - and once more when it no longer holds the feat or the row no
/// longer counts, so the script can take everything back.
///
/// The script runs as the creature. Before it runs the creature's local ints say why: <see cref="FeatLocal"/> the
/// feat, <see cref="HasLocal"/> 1 give or 0 take back, <see cref="WhyLocal"/> one of the reasons below. A script
/// should tag what it gives, take the tagged effects off first and give them again, so a second run stacks nothing;
/// SupernaturalEffect keeps them through dispels and rest.
/// </summary>
public sealed class ForkPassive : IWorldSystem
{
    public const string Table = "fork_passive";
    public const string FeatLocal = "OW_PASSIVE_FEAT", HasLocal = "OW_PASSIVE_HAS", WhyLocal = "OW_PASSIVE_WHY";
    public const int Entered = 1, Gained = 2, Levelled = 3, Rested = 4, Revived = 5, Unpolymorphed = 6, Lost = 7, RulesChanged = 8, Asked = 9, DeityChanged = 10;
    const float Every = 1f;

    sealed class State
    {
        public readonly HashSet<int> Rows = [];
        public int Levels;
        public bool Dead, Polymorphed, Resting, Tabletop, Again;
        public string Deity = "";
    }

    readonly World _world;
    readonly ConditionalWeakTable<Creature, State> _states = new();
    float _wait;
    bool _spellLikeSeen;

    /// <summary>Told each run: the creature, the script, the feat, 1 give or 0 take back, the reason.</summary>
    public Action<Creature, string, int, int, int>? Ran;

    public ForkPassive(World world) => _world = world;

    /// <summary>Runs the creature's rows again at the next look (a script asks after it stripped its own effects).</summary>
    public void Again(Creature c) { if (_states.TryGetValue(c, out var s)) s.Again = true; }

    public void Step(float dt)
    {
        if ((_wait -= dt) > 0) return;
        _wait = Every;
        bool gifts = _world.Resources.TwoDA(ForkFeatGifts.Table).RowCount > 0 || _world.Resources.TwoDA(ForkMonsterClass.Table).RowCount > 0;
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
            if (c.Area != null && !c.IsDead && (gifts || ForkFeatGifts.Moves(c))) ForkFeatGifts.Sync(_world, c);   // requests 380, 677: speeds a feat or an effect gives
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())   // A13: the warlock's class features under the native invocations
            if (c.Area != null && !c.IsDead && (CreatureRules.ClassLevel(c, ForkInvocationsClass.Warlock) > 0 || c.Locals.Strings.ContainsKey(ForkInvocationsClass.SignLocal) || c.Locals.Ints.ContainsKey(ForkInvocationsClass.TakeTenMarker)))
                ForkInvocationsClass.Sync(_world, c);
        if (_world.Resources.TwoDA(ForkRage.Table).RowCount > 0)
            foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
                if (c.Area != null && !c.IsDead) ForkRage.Sync(_world, c);               // request 380: a rage that lasts longer
        if (_world.Resources.TwoDA(ForkNaturalEnergy.Table).RowCount > 0)
            foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
                if (c.Area != null && !c.IsDead) ForkNaturalEnergy.Sync(_world, c);      // request 643
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
            if (c.Area != null && !c.IsDead && c.Locals.Strings.Keys.Any(k => k.StartsWith(Progression.ForkVariantPick.Local, StringComparison.Ordinal))) Progression.ForkVariantPick.Sync(_world, c);   // request 453: a picked spell's abilities
        if (_world.Resources.TwoDA(ForkSpellLikeTable.Table).RowCount > 0 || ForkSpellLikeTable.HasRaceGrants(_world) || _spellLikeSeen)
        {
            bool any = false;
            foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
                if (c.Area != null && !c.IsDead) { ForkSpellLikeTable.Sync(_world, c); any |= c.SpellAbilities.Any(a => a.TableRow >= 0); }   // request 412
            _spellLikeSeen = any;
        }
        var table = _world.Resources.TwoDA(Table);
        if (table.RowCount == 0) return;
        bool tabletop = ForkRaceGaps.Tabletop(_world);
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
        {
            if (c.Area == null || c.IsDestroyed) continue;
            Look(table, c, tabletop);
        }
    }

    void Look(Aurora.Formats.TwoDA table, Creature c, bool tabletop)
    {
        bool known = _states.TryGetValue(c, out var s);
        s ??= _states.GetValue(c, _ => new());
        bool dead = c.IsDead, polymorphed = c.PolymorphForm != null, resting = c.IsResting;
        int levels = c.Classes.Sum(k => k.Level);
        int why = !known ? Entered
            : s.Again ? Asked
            : s.Tabletop != tabletop ? RulesChanged
            : s.Dead && !dead ? Revived
            : s.Polymorphed && !polymorphed ? Unpolymorphed
            : s.Resting && !resting ? Rested
            : s.Levels != levels ? Levelled
            : !string.Equals(s.Deity, c.Deity, StringComparison.Ordinal) ? DeityChanged
            : 0;
        (s.Dead, s.Polymorphed, s.Resting, s.Levels, s.Tabletop, s.Again, s.Deity) = (dead, polymorphed, resting, levels, tabletop, false, c.Deity);
        if (dead) return;                        // what a corpse lost comes back when it stands up: the rows are looked at then
        for (int r = 0; r < table.RowCount; r++)
        {
            int feat = table.GetInt(r, "Feat", -1);
            string script = table.Get(r, "Script");
            if (feat < 0 || script.Length == 0) continue;
            int rules = table.GetInt(r, "Pnp", 0);
            bool has = (rules == 0 || rules == (tabletop ? 1 : 2)) && c.Feats.Contains(feat);
            bool had = s.Rows.Contains(r);
            if (has && (!had || why != 0)) { s.Rows.Add(r); Run(c, script, feat, 1, had ? why : why == 0 ? Gained : why); }
            else if (!has && had) { s.Rows.Remove(r); Run(c, script, feat, 0, why == RulesChanged ? RulesChanged : Lost); }
        }
    }

    void Run(Creature c, string script, int feat, int has, int why)
    {
        var ints = c.Locals.Ints;
        ints[FeatLocal] = feat; ints[HasLocal] = has; ints[WhyLocal] = why;
        Ran?.Invoke(c, script, feat, has, why);
        try { _world.Scripts?.Run(script, c.Id); }
        finally { ints.Remove(FeatLocal); ints.Remove(HasLocal); ints.Remove(WhyLocal); }
    }
}
