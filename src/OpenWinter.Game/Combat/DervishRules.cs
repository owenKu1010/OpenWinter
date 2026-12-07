using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Dervish (Complete Warrior 25-27; a fork addition). The dance itself is an effect its script puts on
/// (<see cref="DanceTag"/>). Under the tabletop rules a dancer moves five feet before each attack of the round, which
/// draws attacks of opportunity unless she tumbles; under <see cref="SkillSystem.ClassicRulesVariable"/> the dance is only its bonuses.
/// </summary>
public static class DervishRules
{
    public const int FeatDance = 27280, FeatArmor = 27281, FeatMastery = 27282, FeatSlashing = 27283, FeatFast = 27284,
        FeatReaction = 27286, FeatParry = 27287, FeatCuts = 27289;
    public const string DanceTag = "ZH_DervishDance", CutsTag = "ZH_ThousandCuts";
    const int BaseScimitar = 53, LightArmour = 3, TumbleDc = 15, FullSpeedPenalty = 10;

    static bool Owns(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>fork_classfeat.2da (Feat, Class): the levels of the class a feat's strength follows, 0 without the feat.</summary>
    public static int Level(World w, Creature c, int feat)
    {
        if (!Owns(w, c, feat)) return 0;
        var table = w.Resources.TwoDA("fork_classfeat");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Feat", -1) == feat) return CreatureRules.ClassLevel(c, table.GetInt(i, "Class", -1));
        return 0;
    }

    public static bool Dancing(Creature c) => c.Effects.Any(e => e.Tag == DanceTag);

    /// <summary>Neither armour heavier than light, nor (when asked) a shield, nor more than a light load.</summary>
    public static bool Unburdened(World w, Creature c, bool shieldToo) =>
        CreatureRules.ArmourBaseAC(w, c) <= LightArmour && c.LoadStage <= 0 && !(shieldToo && CreatureRules.ShieldBaseAC(w, c) > 0);

    /// <summary>AC Bonus (kept against touch attacks and when flat-footed), and Elaborate Parry's +4 while fighting defensively.</summary>
    public static int ArmorBonus(World w, Creature c)
    {
        int bonus = 0, level = Level(w, c, FeatArmor);
        if (level > 0 && Unburdened(w, c, shieldToo: true) && CreatureRules.MovementSpeedFactor(w, c) > 0) bonus = 1 + (level - 1) / 4;
        if (Owns(w, c, FeatParry) && Defensive(w, c)) bonus += 4;
        return bonus;
    }

    /// <summary>Fighting defensively or total defence; the classic game has neither: Expertise and Parry stand for them.</summary>
    public static bool Defensive(World w, Creature c) =>
        c.ActionModes.Contains(CombatK.ModeParry) || c.ActionModes.Contains(CombatK.ModeExpertise)
        || c.ActionModes.Contains(CombatK.ModeImprovedExpertise) || RulesToggles.PnpExpertise && RulesToggles.ExpertiseStep(c) > 0 || ForkManeuvers.Defending(w, c);

    /// <summary>The dance's bonus on attack and damage rolls with a slashing weapon: +1, and +1 more at each odd level.</summary>
    public static int DanceBonus(World w, AttackContext a, WeaponStats s) =>
        a.Ranged || s.Unarmed || s.Type is not (3 or 4) || !Dancing(a.Attacker) ? 0 : (Level(w, a.Attacker, FeatDance) + 1) / 2;

    /// <summary>Slashing Blades: a scimitar counts as a light weapon.</summary>
    public static bool LightScimitar(World w, Creature c, WeaponStats s) => s.BaseItem == BaseScimitar && Owns(w, c, FeatSlashing);

    /// <summary>Fast Movement: +5 feet at 2nd level, +10 at 5th, +15 at 8th, on the race's own speed.</summary>
    public static float SpeedFactor(World w, Creature c)
    {
        int level = Level(w, c, FeatFast);
        if (level <= 0 || !Unburdened(w, c, shieldToo: false)) return 1f;
        return 1f + (level + 1) / 3 * 5f / CreatureRules.LandSpeedFeet(w, c);
    }

    public static int InitiativeBonus(World w, Creature c) => Owns(w, c, FeatReaction) ? 2 : 0;

    /// <summary>Movement Mastery: 10 is taken on a Tumble, Perform or Jump (a module skill) check whenever that succeeds.</summary>
    public static bool TakesTen(World w, Creature c, int skill) =>
        Owns(w, c, FeatMastery) && w.Resources.TwoDA("skills").Get(skill, "Label") is "Tumble" or "Perform" or "Jump";

    // ------------------------------------------------------------------ the round

    /// <summary>
    /// A round of attacks starts. A Thousand Cuts doubles its ordinary melee attacks (not the extra ones haste gives, which
    /// do not add to it); the copies need no step of their own. It lasts for one round, so the next start ends it.
    /// </summary>
    public static List<PlannedAttack> StartRound(World w, Creature c, List<PlannedAttack> plan)
    {
        c.DanceMoved = 0;
        c.DanceProvoked = false;
        if (!c.Effects.Any(e => e.Tag == CutsTag)) { c.CutsUsed = false; return plan; }
        if (c.CutsUsed)
        {
            w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == CutsTag);
            c.CutsUsed = false;
            return plan;
        }
        var rules = w.System<CombatSystem>().Rules as CreatureCombatRules;
        var doubled = new List<PlannedAttack>();
        foreach (var p in plan)
        {
            doubled.Add(p);
            if (p.Extra || p.OpportunityTarget != GameObject.InvalidId || rules?.Stats(p.Weapon).Ranged == true) continue;
            doubled.Add(new PlannedAttack { Weapon = p.Weapon, OffHand = p.OffHand, Penalty = p.Penalty, Secondary = p.Secondary, NoStep = true });
        }
        c.CutsUsed = true;
        return doubled;
    }

    /// <summary>How far the dancer may move in a round, in feet.</summary>
    static float SpeedFeet(World w, Creature c) =>
        CreatureRules.LandSpeedFeet(w, c) * SpeedFactor(w, c) * CreatureRules.MovementSpeedFactor(w, c);

    /// <summary>
    /// The dancer's five feet before a planned attack. False when she can't make them (no room, no movement left, or an
    /// attack of opportunity stopped her), which costs her the attack.
    /// </summary>
    public static bool StepToStrike(World w, Creature c, GameObject target, PlannedAttack planned, int attacksLeft)
    {
        if (!ForkClassRules.Pnp(w) || planned.OpportunityTarget != GameObject.InvalidId || !Dancing(c) || c.Area == null) return true;
        if (planned.NoStep) return !c.DanceMissedStep;          // the second cut goes with the first
        c.DanceMissedStep = true;
        var combat = w.System<CombatSystem>();
        float speed = SpeedFeet(w, c);
        if (c.DanceMoved + 5 > speed || Landing(w, c, target) is not { } way) return false;
        if (!c.DanceProvoked)
        {
            c.DanceProvoked = true;
            Provoke(w, c, combat, fast: attacksLeft * 5 > speed / 2);
            if (c.IsDead || !CombatSystem.CanAttack(c)) return false;
        }
        var from = new Vector2(c.Position.X, c.Position.Y);
        if (!Movement.StepTo(w, c, way)) return false;
        c.DanceFrom = from;
        c.DanceMoved += 5;
        c.DanceMissedStep = false;
        c.Facing = MathF.Atan2(target.Position.Y - c.Position.Y, target.Position.X - c.Position.X);
        w.MarkChanged(c);
        return true;
    }

    /// <summary>The dance's movement draws one attack of opportunity from each enemy threatening her, unless she tumbles past it (Player's Handbook, Tumble).</summary>
    static void Provoke(World w, Creature c, CombatSystem combat, bool fast)
    {
        var skills = w.System<SkillSystem>();
        int dc = TumbleDc, penalty = fast ? -FullSpeedPenalty : 0;   // accelerated tumbling
        foreach (var foe in c.Area!.Objects.OfType<Creature>().Where(o => combat.Threatens(o, c)).ToList())
        {
            if (c.IsDead) return;
            if (!skills.CanUse(c, SkillIds.Tumble) || !skills.Check(c, SkillIds.Tumble, dc, penalty).Success) combat.AttackOfOpportunity(foe, c);
            dc += 2;
        }
    }

    /// <summary>
    /// Five feet that leave the target in reach and don't lead back to the square just left, round the target by
    /// preference. The way is returned, or null when there is none.
    /// </summary>
    static Vector2? Landing(World w, Creature c, GameObject target)
    {
        var combat = w.System<CombatSystem>();
        var at = new Vector2(c.Position.X, c.Position.Y);
        var foe = new Vector2(target.Position.X, target.Position.Y);
        float reach = combat.MeleeReach(c, target), stand = combat.MeleeDistance(c, target);
        Vector2? best = null;
        float bestScore = float.MaxValue;
        const int Ways = 24;
        for (int i = 0; i < Ways; i++)
        {
            float angle = i * 2 * MathF.PI / Ways;
            var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * FiveFootStep.Reach;
            float distance = Vector2.Distance(at + way, foe);
            if (distance > reach || distance < stand / 2) continue;
            float score = MathF.Abs(distance - stand);
            if (c.DanceMoved > 0)
            {
                float back = Vector2.Distance(at + way, c.DanceFrom);
                if (back < FiveFootStep.Reach / 2) continue;       // the square just left
                score -= back * 0.1f;                              // keep going round the same way
            }
            if (score >= bestScore || !Movement.CanStepTo(w, c, way)) continue;
            best = way;
            bestScore = score;
        }
        return best;
    }

    /// <summary>A dancer whose foe fell goes on to the nearest enemy she can still reach this round.</summary>
    public static Creature? NextFoe(World w, Creature c, GameObject old)
    {
        if (!ForkClassRules.Pnp(w) || !Dancing(c) || c.Area == null) return null;
        var combat = w.System<CombatSystem>();
        float feet = SpeedFeet(w, c) - c.DanceMoved;
        Creature? best = null;
        float bestDistance = float.MaxValue;
        foreach (var e in c.Area.Objects.OfType<Creature>())
        {
            if (e == c || e == old || e.IsDestroyed || HitPoints.IsDead(e) || !w.Factions.IsEnemyOf(c, e) || !CombatHooks.CanSee(w, c, e)) continue;
            float d = Vector2.Distance(new(c.Position.X, c.Position.Y), new(e.Position.X, e.Position.Y));
            if (d - combat.MeleeDistance(c, e) > feet * 0.3048f || d >= bestDistance) continue;
            best = e;
            bestDistance = d;
        }
        return best;
    }
}
