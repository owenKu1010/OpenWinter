using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's AI for what the base game's talent system does not know: martial maneuvers and psionic powers
/// (a fork addition, docs/ABILITY_AI.md). For any creature in a player's service (henchman, cohort, companion,
/// familiar, summons) that nobody is driving; the stock scripts go on doing the rest (spells, feats, attacking).
/// Off until tried in the game: the module integer <see cref="Switch"/>.
/// </summary>
public static class ForkAbilityAi
{
    public const string Switch = "OW_ABILITY_AI";
    const float Reach = 20f, Close = 3f;
    /// <summary>The augmentation the AI itself set, plus one: a different value is the player's, and stays.</summary>
    public const string AugmentMark = "OW_ABILITY_AI_AUGMENT";
    /// <summary>At most one buffing power in this many seconds.</summary>
    const double BuffEvery = 60;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Creature, object> BuffedAt = [];

    public static bool On(World w) => w.Module.Locals.Ints.GetValueOrDefault(Switch) != 0;

    /// <summary>A creature a player's side owns (through any chain of masters) and that no player is playing.</summary>
    public static bool Serves(World w, Creature c)
    {
        if (c.IsPC || c.HasPlayer) return false;
        var at = c;
        for (int i = 0; i < 4 && w.Get<Creature>(at.Master) is { } master; i++)
        {
            if (master.HasPlayer || master.IsPC) return true;
            at = master;
        }
        return false;
    }

    public static bool Ready(World w, Creature c) =>
        !c.IsDestroyed && !c.IsDead && c.CurrentHitPoints > 0 && c.Commandable && c.InCombat && c.Area != null
        && Serves(w, c) && c.Actions.FirstOrDefault() is not (CastSpellAction or UseFeatAction or ManeuverMeditationAction);

    /// <summary>One decision: a maneuver, or failing that a power. True when something was ordered.</summary>
    public static bool Act(World w, Creature c) => Maneuver(w, c) || Power(w, c);

    static Creature? Enemy(World w, Creature c, float within) =>
        w.AllObjects.OfType<Creature>()
            .Where(e => e != c && !e.IsDestroyed && !e.IsDead && e.CurrentHitPoints > 0 && e.Area == c.Area
                && w.Factions.IsEnemy(c, e) && Vector3.Distance(e.Position, c.Position) <= within)
            .MinBy(e => Vector3.DistanceSquared(e.Position, c.Position));

    /// <summary>An attack that goes on by itself gives way, as it does to a player's order.</summary>
    static void MakeRoom(World w, Creature c)
    {
        if (c.Actions.FirstOrDefault() is AttackAction attack)
        {
            attack.Cancel(w, c);
            c.Actions.Remove(attack);
        }
    }

    // ---------------------------------------------------------------- martial maneuvers

    /// <summary>
    /// Nobody readies maneuvers for a creature of the engine's: the highest strikes and boosts it knows, one place kept for a
    /// counter. (A crusader's are granted by the rules, from what is readied.)
    /// </summary>
    public static void ReadyFor(World w, Creature c, int cls)
    {
        if (PrcManeuvers.Readied(w, c, cls).Count > 0) return;
        var known = PrcManeuvers.Known(w, c, cls);
        var mine = PrcManeuvers.Catalog(w, cls).Where(m => known.Contains(m.Feat)).OrderByDescending(m => m.Level).ToList();
        var attacks = mine.Where(m => m.Type is PrcManeuvers.TypeStrike or PrcManeuvers.TypeBoost).ToList();
        var counters = mine.Where(m => m.Type == PrcManeuvers.TypeCounter).ToList();
        int max = PrcManeuvers.ReadiedMax(w, c, cls);
        var pick = attacks.Take(counters.Count > 0 && max > 2 ? max - 1 : max).ToList();
        pick.AddRange(counters.Take(Math.Max(0, max - pick.Count)));
        if (pick.Count == 0) return;
        PrcManeuvers.SetReadied(w, c, cls, pick.Select(m => m.Spell).ToList());
        if (cls == CrusaderGrant.ClassCrusader && c.InCombat) CrusaderGrant.BeginEncounter(w, c);
    }

    /// <summary>
    /// One maneuver: a stance when none is on; a counter when hurt with an enemy at hand; else the highest strike or boost; a
    /// counter when nothing else is left and an enemy is at hand; else getting the spent ones back (warblade, swordsage).
    /// </summary>
    public static bool Maneuver(World w, Creature c)
    {
        foreach (var held in c.Classes.ToList())
        {
            int cls = held.Class;
            if (held.Level <= 0 || !PrcManeuvers.Exists(w, cls)) continue;
            ReadyFor(w, c, cls);
            var known = PrcManeuvers.Known(w, c, cls);
            var mine = PrcManeuvers.Catalog(w, cls).Where(m => known.Contains(m.Feat)).OrderByDescending(m => m.Level).ToList();
            // A stance first, when none is on.
            if (PrcManeuvers.ActiveStances(c).One == 0
                && mine.FirstOrDefault(m => m.Type == PrcManeuvers.TypeStance) is { Feat: > 0 } stance && Use(w, c, stance, c))
                return true;
            if (Enemy(w, c, Reach) is not { } enemy) continue;
            bool close = Vector3.Distance(enemy.Position, c.Position) <= Close;
            bool Counter() => close && mine.Any(m => m.Type == PrcManeuvers.TypeCounter && Use(w, c, m, c));
            if (c.CurrentHitPoints * 2 < c.MaxHitPoints && Counter()) return true;
            foreach (var m in mine.Where(m => m.Type is PrcManeuvers.TypeStrike or PrcManeuvers.TypeBoost))
                if (Use(w, c, m, m.Type == PrcManeuvers.TypeStrike ? enemy : c)) return true;
            if (Counter()) return true;
            if (Recover(w, c, cls, mine)) return true;
        }
        return false;
    }

    /// <summary>
    /// With every readied strike and boost spent: a warblade gets them all back, a swordsage the highest one, each the way the
    /// player's own recovery does it (docs/ABILITY_AI.md). A crusader has none to do.
    /// </summary>
    static bool Recover(World w, Creature c, int cls, List<PrcManeuver> mine)
    {
        if (cls is not (ForkMartial.ClassSwordsage or ForkMartial.ClassWarblade) || ManeuverRecovery.Pending(c)) return false;
        var readied = PrcManeuvers.Readied(w, c, cls);
        var spent = PrcManeuvers.Expended(w, c, cls);
        var attacks = mine.Where(m => m.Type is PrcManeuvers.TypeStrike or PrcManeuvers.TypeBoost && readied.Contains(m.Spell)).ToList();
        if (attacks.Count == 0 || !attacks.All(m => spent.Contains(m.Spell))) return false;
        bool warblade = cls == ForkMartial.ClassWarblade;
        if (warblade && TurnEconomy.PnpMode)
        {
            ManeuverRecovery.BeginWarblade(w, c);
            return true;
        }
        bool full = !warblade && TurnEconomy.PnpMode;
        if (full && TurnEconomy.Check(w, c, TurnEconomy.FullRound, true) != null) return false;
        MakeRoom(w, c);
        c.Actions.Add(new ManeuverMeditationAction { Class = cls, Spell = warblade ? 0 : attacks[0].Spell, FullRound = full });
        return true;
    }

    static bool Use(World w, Creature c, PrcManeuver m, Creature target)
    {
        if (!PrcManeuvers.CanUse(w, c, m.Feat, out _) || !CreatureRules.HasFeat(w, c, m.Feat, ignoreUses: true)) return false;
        MakeRoom(w, c);
        int before = c.Actions.Count;
        UseFeatAction.Order(w, c, m.Feat, 0, target.Id, default);
        return c.Actions.Count > before;
    }

    // ---------------------------------------------------------------- psionic powers

    /// <summary>spells.2da Category of the healing spells (areas 4, touch 5).</summary>
    static bool Heals(World w, int spell) => Category(w, spell) is 4 or 5;

    /// <summary>The Categories of enhancements (8-10) and protections (12-14).</summary>
    static bool Buffs(World w, int spell) => Category(w, spell) is >= 8 and <= 10 or >= 12 and <= 14;

    static int Category(World w, int spell) => w.Resources.TwoDA("spells").GetInt(spell, "Category", 0);

    /// <summary>
    /// What to manifest now, of the powers (class, spell, level) the creature has and can pay for: healing when a friend
    /// (its master or itself) is under half; else, once a minute, a buff neither has yet; else the highest hostile one at the
    /// nearest enemy in range.
    /// </summary>
    public static (int Class, int Spell, Creature Target)? ChoosePower(World w, Creature c, IEnumerable<(int Class, int Spell, int Level)> powers, int points)
    {
        var usable = powers.Where(p => p.Level > 0 && ForkPsionics.BaseCost(w, p.Spell, p.Level) <= points).OrderByDescending(p => p.Level).ToList();
        if (usable.Count == 0) return null;
        var friends = new[] { c, w.Get<Creature>(c.Master) }.OfType<Creature>().Where(f => f.Area == c.Area && !f.IsDead).ToList();
        bool Reaches(int spell, Creature f) => f == c || !SpellTable.IsPersonal(w, spell)
            && Vector3.Distance(f.Position, c.Position) <= Math.Max(SpellTable.TouchRange, SpellTable.Range(w, spell));
        if (friends.FirstOrDefault(f => f.CurrentHitPoints * 2 < f.MaxHitPoints) is { } hurt)
            foreach (var p in usable)
                if (Heals(w, p.Spell) && Reaches(p.Spell, hurt)) return (p.Class, p.Spell, hurt);
        if (!BuffedAt.TryGetValue(c, out var at) || w.Time - (double)at >= BuffEvery)
            foreach (var p in usable)
                if (!SpellTable.Hostile(w, p.Spell) && Buffs(w, p.Spell)
                    && friends.FirstOrDefault(f => Reaches(p.Spell, f) && f.Effects.All(e => e.SpellId != p.Spell)) is { } friend)
                    return (p.Class, p.Spell, friend);
        foreach (var p in usable)
        {
            if (!SpellTable.Hostile(w, p.Spell) || SpellTable.IsPersonal(w, p.Spell)) continue;
            if (Enemy(w, c, Math.Max(SpellTable.TouchRange, SpellTable.Range(w, p.Spell))) is { } enemy) return (p.Class, p.Spell, enemy);
        }
        return null;
    }

    /// <summary>
    /// Puts <paramref name="points"/> toward augmenting (the manifester level still limits it), unless the player has set the
    /// creature's augmentation themself.
    /// </summary>
    public static void Augment(Creature c, int points)
    {
        int now = c.Locals.Ints.GetValueOrDefault(ForkPsionics.LocalAugment), mark = c.Locals.Ints.GetValueOrDefault(AugmentMark);
        if (now != 0 && now != mark - 1) return;
        ForkPsionics.SetAugment(c, points);
        c.Locals.Ints[AugmentMark] = Math.Max(0, points) + 1;
    }

    static IEnumerable<(int Class, int Spell, int Level)> Powers(World w, Creature c)
    {
        foreach (int cls in ForkPsionics.ClassesOf(w, c).ToList())
        {
            var held = c.Classes.FirstOrDefault(k => k.Class == cls);
            var spells = (held?.KnownSpells.SelectMany(l => l) ?? [])
                .Concat(ForkPsionics.ExtraPowers(w, c, cls).Select(p => p.Spell)).Distinct().ToList();
            foreach (int spell in spells)
                if (ForkPsionics.PowerLevel(w, c, cls, spell) is var level and > 0 && ForkPsionics.FindPowerOf(w, c, cls, spell) != null)
                    yield return (cls, spell, level);
        }
    }

    static bool Power(World w, Creature c)
    {
        if (!ForkPsionics.On(w) || !ForkPsionics.ClassesOf(w, c).Any()) return false;
        if (ChoosePower(w, c, Powers(w, c).ToList(), ForkPsionics.PointsLeft(w, c)) is not var (cls, spell, target)) return false;
        if (Buffs(w, spell) && !SpellTable.Hostile(w, spell)) BuffedAt.AddOrUpdate(c, w.Time);
        int level = ForkPsionics.PowerLevel(w, c, cls, spell);
        Augment(c, ForkPsionics.PointsLeft(w, c) - ForkPsionics.BaseCost(w, spell, level));
        if (ForkPsionics.FindPowerOf(w, c, cls, spell) == null) Augment(c, 0);
        MakeRoom(w, c);
        if (ForkPsionics.ManifestAtOnce(w, c, spell, cls, target.Id, Location.Invalid)) return true;
        var cast = new CastSpellAction { Spell = spell, Target = target.Id, Class = cls };
        if (!cast.Queued(w, c)) return false;
        c.Actions.Add(cast);
        return true;
    }
}

/// <summary>Each of the creatures the ability AI serves decides once a round.</summary>
public sealed class ForkAbilityAiSystem : IWorldSystem
{
    readonly World _world;
    readonly Dictionary<uint, float> _wait = new();
    float _tick;

    public ForkAbilityAiSystem(World world) { _world = world; }

    public void Step(float dt)
    {
        if ((_tick += dt) < 1 || !ForkAbilityAi.On(_world)) return;
        float passed = _tick;
        _tick = 0;
        foreach (var id in _wait.Keys.ToList())
            if ((_wait[id] -= passed) <= 0) _wait.Remove(id);
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(c => c.InCombat).ToList())
            if (!_wait.ContainsKey(c.Id) && ForkAbilityAi.Ready(_world, c) && ForkAbilityAi.Act(_world, c))
                _wait[c.Id] = 6;
    }
}
