using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The combat form feats (Player's Handbook II 75-77) in the engine, in place of PRC8's scripts (prc_combatfocus): only
/// when the fork system <see cref="System"/> plays the new version (tabletop rules). Combat Focus starts with the
/// creature's first hit in an encounter and lasts 10 rounds and one more for each other combat form feat; once an
/// encounter (it can start again after the creature has left combat). While it lasts: Will saves +2 (+4 with three or
/// more combat form feats); Combat Stability +4 (+8) against bull rush, trip, grapple, disarm and overrun; Combat Defense
/// the Dodge bonus against any opponent (switching it is an immediate action) and +1 more with three or more; Combat Vigor
/// fast healing 2 (4); Combat Awareness blindsight 5 feet with three or more. Combat Strike: using the feat (a swift
/// action) ends the focus for +the number of combat form feats to attack and damage until the round is over. Awareness's
/// knowing the hit points of those adjacent is <see cref="SeesExactHitPoints"/> (request 573). fork_system.2da PrcScripts (request 535) keeps PRC8's
/// prc_combatfocus from running while this is on.
/// A script may start the focus with the local float <see cref="UntilLocal"/> (game time it ends).
/// </summary>
public static class ForkCombatFocus
{
    public const string System = "COMBATFORMS";
    public const int FeatFocus = 26020, FeatAwareness = 26021, FeatDefense = 26022, FeatStability = 26023, FeatStrike = 26024, FeatVigor = 26025;
    public const string UntilLocal = "OW_COMBAT_FOCUS_UNTIL", UsedLocal = "OW_COMBAT_FOCUS_USED", Tag = "OW_COMBAT_FOCUS", StrikeSource = "OW_COMBAT_STRIKE";
    static readonly int[] Forms = [FeatFocus, FeatAwareness, FeatDefense, FeatStability, FeatStrike, FeatVigor];

    public static bool On(World w) => ForkSystems.On(w, System);

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>How many combat form feats the creature has.</summary>
    public static int Count(World w, Creature c) => Forms.Count(f => Has(w, c, f));

    /// <summary>Whether the creature is in combat focus now.</summary>
    public static bool Focused(World w, Creature c) =>
        On(w) && c.Locals.Floats.TryGetValue(UntilLocal, out float until) && w.Time < until;

    /// <summary>
    /// Request 573 (Combat Awareness, Player's Handbook II p.76): whether the viewer, in combat focus with the feat, knows the exact current
    /// and maximum hit points of the creature. Only a creature that is adjacent (its centre within 7.5 feet of the viewer's: a diagonal
    /// square counts) and alive, not the viewer itself, and only while the COMBATFORMS system plays the new version. The target frame
    /// (HudFeed) shows the numbers when this is true; scripts ask OW_CanSeeExactHitPoints.
    /// </summary>
    public static bool SeesExactHitPoints(World w, Creature viewer, GameObject target) =>
        target is Creature t && t != viewer && !t.IsDead && t.Area != null && t.Area == viewer.Area && On(w) && Has(w, viewer, FeatAwareness) && Focused(w, viewer)
        && global::System.Numerics.Vector3.Distance(viewer.Position, t.Position) <= 7.5f * CreatureRules.FeetToMeters;

    /// <summary>A hit of the creature's: its first in the encounter starts the focus.</summary>
    public static void OnHit(World w, Creature c)
    {
        if (c.IsDead || c.Locals.Ints.GetValueOrDefault(UsedLocal) != 0 || !On(w) || !Has(w, c, FeatFocus)) return;
        int forms = Count(w, c);
        float seconds = (10 + forms - 1) * CombatSystem.RoundSeconds;
        c.Locals.Ints[UsedLocal] = 1;
        c.Locals.Floats[UntilLocal] = (float)(w.Time + seconds);
        if (Has(w, c, FeatVigor))
        {
            var k = EffectConstants.Of(w);
            var heal = new Effect { Type = k.Regenerate, SubType = k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = Tag };
            heal.Ints[0] = forms >= 3 ? 4 : 2; heal.Floats[0] = CombatSystem.RoundSeconds;
            w.System<EffectSystem>().Apply(heal, k.Temporary, c, seconds);
        }
        ForkManeuvers.Tell(w, c, "Combat focus.");
    }

    /// <summary>
    /// Combat Strike used: true when this took the feat (the new version is played and the creature has it); without the
    /// focus nothing happens. The bonus goes when the round is over.
    /// </summary>
    public static bool Strike(World w, Creature c)
    {
        if (!On(w) || !Has(w, c, FeatStrike)) return false;
        if (!Focused(w, c)) { ForkManeuvers.Tell(w, c, "Combat strike: it takes combat focus."); return true; }
        int forms = Count(w, c);
        End(w, c);
        ForkBonuses.Grant(w, c, StrikeSource, "Attack", "untyped", forms, "Session");
        ForkBonuses.Grant(w, c, StrikeSource, "Damage", "untyped", forms, "Session");
        uint id = c.Id;
        w.After(CombatSystem.RoundSeconds, () => { if (w.Get(id) is Creature still) ForkBonuses.Revoke(w, still, StrikeSource); });
        ForkManeuvers.Tell(w, c, $"Combat strike: +{forms} to attack and damage this round.");
        return true;
    }

    /// <summary>The focus is over now, with what came with it.</summary>
    public static void End(World w, Creature c)
    {
        c.Locals.Floats.Remove(UntilLocal);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == Tag);
    }

    /// <summary>The creature leaves combat: the next encounter may bring the focus again.</summary>
    public static void OnLeave(Creature c) => c.Locals.Ints.Remove(UsedLocal);

    /// <summary>The focus's bonus on Will saves.</summary>
    public static int Will(World w, Creature c) => Focused(w, c) ? Count(w, c) >= 3 ? 4 : 2 : 0;

    /// <summary>Combat Stability's bonus on resisting bull rush, trip, grapple, disarm and overrun.</summary>
    public static int Stability(World w, Creature c) => Has(w, c, FeatStability) && Focused(w, c) ? Count(w, c) >= 3 ? 8 : 4 : 0;

    /// <summary>Combat Defense: whether Dodge counts against every opponent, and how much it adds beyond Dodge's own.</summary>
    public static (bool Any, int Extra) Defense(World w, Creature c) =>
        Has(w, c, FeatDefense) && Focused(w, c) ? (true, Count(w, c) >= 3 ? 1 : 0) : (false, 0);

    /// <summary>Combat Awareness's blindsight, in feet.</summary>
    public static int Blindsight(World w, Creature c) => Has(w, c, FeatAwareness) && Focused(w, c) && Count(w, c) >= 3 ? 5 : 0;
}
