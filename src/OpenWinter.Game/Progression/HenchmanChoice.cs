using System.Runtime.CompilerServices;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Progression;

/// <summary>
/// A player chooses the levels of its own henchmen (a fork addition, under classic and tabletop rules alike): the level-up
/// requests with a "target". Only a henchman, only its own player, and only with the experience the level needs, which is what
/// LevelUpHenchman asks for too. Familiars, animal companions, summons and dominated creatures have their levels from elsewhere.
///
/// A henchman levels as its module says unless its player wants to choose (the local int OW_HENCH_MANUAL, kept with the
/// creature). LevelUpHenchman then gives it nothing while it serves a player, but answers with the level it would have come to:
/// modules call it until that answer is high enough, or take 0 for a failure and try another class. The module local int
/// OW_HENCH_NO_CHOICE keeps all of this off.
/// </summary>
public static class HenchmanChoice
{
    public const string ManualLocal = "OW_HENCH_MANUAL", OffLocal = "OW_HENCH_NO_CHOICE";

    /// <summary>How often LevelUpHenchman was answered for a creature at one moment.</summary>
    sealed class Answered { public double Time; public int Level, Count; }
    static readonly ConditionalWeakTable<Creature, Answered> Answers = new();

    public static bool IsManual(Creature c) => c.Locals.Ints.GetValueOrDefault(ManualLocal) != 0;

    static bool Off(World w) => w.Module.Locals.Ints.GetValueOrDefault(OffLocal) != 0;

    /// <summary>Why a player can't choose this creature's levels at all; null when it can.</summary>
    static RuleError? NotIts(World w, Creature player, Creature? c)
    {
        if (c == null || c.IsDestroyed || c.IsPC || c.Master != player.Id || c.AssociateType != AssociateService.Henchman)
            return new("henchman", "That isn't your henchman.");
        return Off(w) ? new("henchman", "This module doesn't let you choose your henchmen's levels.") : null;
    }

    /// <summary>Why a player can't choose a level for this creature now; null when it can.</summary>
    public static RuleError? Refusal(World w, Creature player, Creature? c)
    {
        if (NotIts(w, player, c) is { } no) return no;
        if (player.Area == null || c!.Area != player.Area) return new("henchman", "Your henchman isn't here.");
        if (player.IsDead || c.IsDead) return new("henchman", "Not while one of you is dead.");
        if (player.InCombat || c.InCombat) return new("henchman", "Not in combat.");
        if (w.System<ConversationService>().IsInConversation(c)) return new("henchman", "Your henchman is talking.");
        return c.PolymorphForm != null ? new("henchman", "Your henchman is polymorphed.") : null;
    }

    /// <summary>What the radial menu on a player's own henchman needs: whether its levels can be chosen at all, whether they are, and whether one can be taken now.</summary>
    public static (bool Choice, bool Manual, bool Level) Facts(World w, Creature player, Creature? c)
    {
        if (NotIts(w, player, c) != null) return (false, false, false);
        return (true, IsManual(c!), IsManual(c!) && Refusal(w, player, c) == null && CreatureRules.CanLevelUp(w, c!));
    }

    /// <summary>Whether PRC8's level-up rules apply to this creature's levels: the tabletop rules, PRC8 in the game, a creature that is not a player character.</summary>
    static bool PrcRules(World w, Creature c) => !c.IsPC && !Rules.ForkMetaMagic.Classic(w) && PrcRecommend.Applies(w);

    /// <summary>
    /// PRC8's prerequisite variables (PRC_Prereq..., PRC_ArcSpell...) are worked out by its prc_prereq script, which a player runs
    /// at every level and on entering. A henchman never does, so its variables would read 0 (met) for every condition only a script can
    /// answer: run it before its classes are offered or a level is taken.
    /// </summary>
    public static void RefreshPrerequisites(World w, Creature c)
    {
        if (PrcRules(w, c) && w.Scripts is { } scripts) scripts.Run("prc_prereq", c.Id);
    }

    /// <summary>
    /// What PRC8's level-up check (prc_enforce_feat and its kin) would take the level back for, found before the level is taken: PRC
    /// runs that check on a player after the fact, and nothing runs it on a henchman. Adds a refusal for each feat that does not fit.
    /// </summary>
    public static void PrcFeatErrors(World w, Creature c, LevelChoice ch, LevelPlan plan)
    {
        if (!PrcRules(w, c) || plan.NewClassLevel <= 0) return;
        foreach (int f in PrcRecommend.Conflicts(w, c, ch, plan.NewClassLevel))
            plan.Errors.Add(new("prc-feat", "PRC's level-up rules would take this level back for one of the chosen feats.", Feat: f));
    }

    /// <summary>Whether this is a henchman taking another level of a class it already has.</summary>
    public static bool GoesOn(Creature c, int cls) =>
        !c.IsPC && c.AssociateType == AssociateService.Henchman && CreatureRules.ClassLevel(c, cls) > 0;

    /// <summary>Player rules, except that a henchman goes on in a class of its own that players can't take.</summary>
    public static bool PlayerRules(World w, Creature c, int cls) =>
        c.IsPC || ProgressionRules.IsPlayerClass(w, cls) || CreatureRules.ClassLevel(c, cls) == 0;

    /// <summary>
    /// LevelUpHenchman on a henchman whose player chooses for it: the answer it gets in place of the level, or null for a
    /// creature that levels as ever.
    /// </summary>
    public static int? Answer(World w, Creature c)
    {
        if (c.IsPC || !IsManual(c) || Off(w) || c.AssociateType != AssociateService.Henchman
            || w.Get<Creature>(c.Master) is not { IsPC: true } player) return null;
        var asked = Answers.GetOrCreateValue(c);
        if (asked.Time != w.Time || asked.Level != c.TotalLevel) (asked.Time, asked.Level, asked.Count) = (w.Time, c.TotalLevel, 0);
        int level = c.TotalLevel + asked.Count + 1;
        if (level > CreatureRules.MaxLevel || c.Experience < CreatureRules.XPForLevel(w, level)) return 0;
        if (asked.Count++ == 0) w.Output?.SendMessage(player, $"{c.Name.Resolve(w.Resources.Talk)} can gain a level.");
        return level;
    }

    /// <summary>{ target, on }: whether the player chooses this henchman's levels. Answered with "henchman-manual" { on, errors }.</summary>
    [ClientRequest("henchman-manual")]
    static void Manual(Request r)
    {
        var c = r.Obj<Creature>("target");
        var no = NotIts(r.World, r.Player, c);
        if (no == null)
        {
            if (r.Bool("on")) c!.Locals.Ints[ManualLocal] = 1;
            else c!.Locals.Ints.Remove(ManualLocal);
            c.Locals.Touch(ManualLocal);
        }
        r.World.Output?.Notify("henchman-manual", c ?? r.Player, new
        {
            on = no == null && IsManual(c!),
            errors = (no is { } e ? new List<RuleError> { e } : []).Select(x => new { code = x.Code, message = x.Message }).ToArray(),
        }, r.Player);
    }
}
