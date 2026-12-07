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
    const float Reach = 20f;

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
        && Serves(w, c) && c.Actions.FirstOrDefault() is not (CastSpellAction or UseFeatAction);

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
    /// Nobody readies maneuvers for a creature of the engine's: the highest it knows, strikes and boosts. (A crusader's are
    /// granted by the rules.)
    /// </summary>
    public static void ReadyFor(World w, Creature c, int cls)
    {
        if (cls == 234 || PrcManeuvers.Readied(w, c, cls).Count > 0) return;
        var known = PrcManeuvers.Known(w, c, cls);
        var pick = PrcManeuvers.Catalog(w, cls)
            .Where(m => known.Contains(m.Feat) && m.Type is PrcManeuvers.TypeStrike or PrcManeuvers.TypeBoost)
            .OrderByDescending(m => m.Level).Select(m => m.Spell).Take(PrcManeuvers.ReadiedMax(w, c, cls)).ToList();
        if (pick.Count > 0) PrcManeuvers.SetReadied(w, c, cls, pick);
    }

    static bool Maneuver(World w, Creature c)
    {
        foreach (var held in c.Classes.ToList())
        {
            int cls = held.Class;
            if (held.Level <= 0 || !PrcManeuvers.Exists(w, cls)) continue;
            ReadyFor(w, c, cls);
            var catalog = PrcManeuvers.Catalog(w, cls);
            var known = PrcManeuvers.Known(w, c, cls);
            // A stance first, when none is on.
            if (PrcManeuvers.ActiveStances(c).One == 0
                && catalog.Where(m => m.Type == PrcManeuvers.TypeStance && known.Contains(m.Feat))
                    .OrderByDescending(m => m.Level).FirstOrDefault() is { Feat: > 0 } stance
                && Use(w, c, stance, c))
                return true;
            var enemy = Enemy(w, c, Reach);
            if (enemy == null) continue;
            foreach (var m in catalog.Where(m => m.Type is PrcManeuvers.TypeStrike or PrcManeuvers.TypeBoost && known.Contains(m.Feat))
                         .OrderByDescending(m => m.Level))
            {
                if (!PrcManeuvers.CanUse(w, c, m.Feat, out _)) continue;
                if (Use(w, c, m, m.Type == PrcManeuvers.TypeStrike ? enemy : c)) return true;
            }
            // A warblade with nothing left spends a round getting them back.
            if (cls == 236 && PrcManeuvers.Readied(w, c, cls) is { Count: > 0 } readied
                && PrcManeuvers.Expended(w, c, cls) is var spent && readied.All(spent.Contains))
            {
                ManeuverRecovery.BeginWarblade(w, c);
                return true;
            }
        }
        return false;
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

    /// <summary>The power points a power costs unaugmented: 2 × level − 1.</summary>
    public static int Cost(int level) => Math.Max(1, 2 * level - 1);

    /// <summary>spells.2da Category of the healing spells (areas 4, touch 5).</summary>
    static bool Heals(World w, int spell) => w.Resources.TwoDA("spells").GetInt(spell, "Category", 0) is 4 or 5;

    /// <summary>
    /// What to manifest now, of the powers (class, spell, level) the creature has and can pay for: healing when a friend
    /// (its master or itself) is under half, else the highest hostile one at the nearest enemy in range.
    /// </summary>
    public static (int Class, int Spell, Creature Target)? ChoosePower(World w, Creature c, IEnumerable<(int Class, int Spell, int Level)> powers, int points)
    {
        var usable = powers.Where(p => p.Level > 0 && Cost(p.Level) <= points).OrderByDescending(p => p.Level).ToList();
        if (usable.Count == 0) return null;
        var hurt = new[] { c, w.Get<Creature>(c.Master) }.OfType<Creature>()
            .FirstOrDefault(f => f.Area == c.Area && !f.IsDead && f.CurrentHitPoints * 2 < f.MaxHitPoints);
        if (hurt != null)
            foreach (var p in usable)
                if (Heals(w, p.Spell) && (!SpellTable.IsPersonal(w, p.Spell) || hurt == c)) return (p.Class, p.Spell, hurt);
        foreach (var p in usable)
        {
            if (!SpellTable.Hostile(w, p.Spell) || SpellTable.IsPersonal(w, p.Spell)) continue;
            if (Enemy(w, c, Math.Max(SpellTable.TouchRange, SpellTable.Range(w, p.Spell))) is { } enemy) return (p.Class, p.Spell, enemy);
        }
        return null;
    }

    static IEnumerable<(int Class, int Spell, int Level)> Powers(World w, Creature c)
    {
        foreach (int cls in ForkPsionics.ClassesOf(w, c).ToList())
        {
            var held = c.Classes.FirstOrDefault(k => k.Class == cls);
            var spells = (held?.KnownSpells.SelectMany(l => l) ?? [])
                .Concat(ForkPsionics.ExtraPowers(w, c, cls).Select(p => p.Spell)).Distinct().ToList();
            foreach (int spell in spells)
                if (ForkPsionics.PowerLevel(w, c, cls, spell) is var level and > 0 && !ForkPsionics.PowerLost(w, c, cls, spell))
                    yield return (cls, spell, level);
        }
    }

    static bool Power(World w, Creature c)
    {
        if (!ForkPsionics.On(w) || !ForkPsionics.ClassesOf(w, c).Any()) return false;
        if (ChoosePower(w, c, Powers(w, c).ToList(), ForkPsionics.PointsLeft(w, c)) is not var (cls, spell, target)) return false;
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
