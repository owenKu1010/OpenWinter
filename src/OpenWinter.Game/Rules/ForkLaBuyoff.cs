using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Buying off level adjustment (Unearthed Arcana, "Reducing Level Adjustments"; system <see cref="ForkSystems.LaBuyoff"/>,
/// tabletop rules; off: PRC8's page in its options conversation). When a character's class levels (racial Hit Dice don't
/// count, nor do the levels of a monster class or a template class, which are the adjustment itself) reach three times its
/// level adjustment it may pay (its effective character level − 1) × 1000 XP to lower the adjustment by one; the next step
/// needs three times the new adjustment in further class levels (+3: 9th, 15th, 18th). The count of steps is PRC8's
/// persistent "LA_Buyoff", so PRC's experience scripts stop counting what was bought. The adjustment is the one those
/// scripts count: the race's (ecl.2da, the tabletop number where filled) and "template_LA".
/// The client reads <see cref="Info"/> in the rules-info notify (la.buyoff) and asks with the request <c>la-buyoff</c>.
/// </summary>
public static class ForkLaBuyoff
{
    public const string CountName = "LA_Buyoff", LastXpName = "ecl_LastExperience";
    public const string DoneMessage = "Your level adjustment is one lower. The experience is spent: your levels stay, but you have to earn it again before the next one.",
        LevelsMessage = "You don't have the class levels to buy off level adjustment yet.",
        XpMessage = "You don't have the experience to buy off level adjustment.",
        NoneMessage = "You have no level adjustment to buy off.";
    /// <summary>Why not, as <see cref="State.Why"/> says it; empty when it can be done.</summary>
    public const string NoAdjustment = "none", ShortLevels = "levels", ShortXp = "xp";

    /// <summary>
    /// Where the character stands: the adjustment left, the steps bought, its class levels that count, the class levels the
    /// next step needs, the experience the step costs now, and why it can't be taken (empty: it can).
    /// </summary>
    public sealed record State(int La, int Bought, int ClassLevels, int Needed, int Cost, string Why);

    /// <summary>The adjustment bought off so far.</summary>
    public static int Bought(World w, Creature c) => Math.Max(0, ForkTemplates.ReadPrc(w, c, CountName));

    /// <summary>
    /// What a step costs: (ECL - 1) x 1000, the one place the price is set. The book's experience includes the adjustment;
    /// here it is counted by Hit Dice, so what is paid has to be earned again (the levels stay).
    /// </summary>
    public static int CostOf(int levels, int la) => Math.Max(0, levels + la - 1) * 1000;

    /// <summary>The class levels the next step needs, for an adjustment of <paramref name="start"/> before any was bought.</summary>
    public static int Needed(int start, int bought)
    {
        int sum = 0;
        for (int i = 0; i <= bought && start - i > 0; i++) sum += 3 * (start - i);
        return sum;
    }

    /// <summary>The creature's class levels, without its racial Hit Dice and without monster and template classes.</summary>
    public static int ClassLevels(World w, Creature c)
    {
        int racial = ForkRacialHitDice.OfRace(w, c.Race).Class, sum = 0;
        foreach (var cc in c.Classes)
            if (cc.Level > 0 && cc.Class != racial && !ForkMonsterClass.IsMonsterClass(w, cc.Class) && !ForkTemplateClass.IsTemplateClass(w, cc.Class))
                sum += cc.Level;
        return sum;
    }

    public static State Info(World w, Creature c)
    {
        int bought = Bought(w, c);
        int start = ForkLevelAdjustment.OfRace(w, c.Race) + ForkTemplates.ReadPrc(w, c);
        int la = Math.Max(0, start - bought), levels = ClassLevels(w, c);
        int needed = la > 0 ? Needed(start, bought) : 0;
        int cost = la > 0 ? CostOf(c.TotalLevel, la) : 0;
        string why = la <= 0 ? NoAdjustment : levels < needed ? ShortLevels : c.Experience < cost ? ShortXp : "";
        return new State(la, bought, levels, needed, cost, why);
    }

    /// <summary>The rules-info notify's la.buyoff: <see cref="Info"/>, or null while the system isn't played.</summary>
    public static object? Describe(World w, Creature c)
    {
        if (!ForkSystems.On(w, ForkSystems.LaBuyoff)) return null;
        var s = Info(w, c);
        return new { la = s.La, bought = s.Bought, classLevels = s.ClassLevels, needed = s.Needed, cost = s.Cost, why = s.Why };
    }

    /// <summary>Takes one step: spends the experience and counts it. False, and nothing spent, when it can't be taken.</summary>
    public static bool Buy(World w, Creature c)
    {
        if (!ForkSystems.On(w, ForkSystems.LaBuyoff)) return false;
        var now = Info(w, c);
        if (now.Why.Length > 0) return false;
        CreatureRules.SetXP(w, c, c.Experience - now.Cost);
        ForkTemplates.WritePrc(w, c, CountName, now.Bought + 1);
        // PRC cuts the experience gained since its last heartbeat: it must count from what is left now.
        ForkTemplates.WritePrc(w, c, LastXpName, c.Experience);
        return true;
    }

    /// <summary>The request: <c>la</c> is the adjustment the player saw, so a second click on the same page buys nothing.</summary>
    [ClientRequest("la-buyoff")]
    static void Ask(Request r)
    {
        var w = r.World;
        if (!ForkSystems.On(w, ForkSystems.LaBuyoff) || r.Player.IsDead) return;
        var now = Info(w, r.Player);
        if (r.Int("la") == now.La)
            w.Output?.SendMessage(r.Player, Buy(w, r.Player) ? DoneMessage
                : now.Why == ShortLevels ? LevelsMessage : now.Why == ShortXp ? XpMessage : NoneMessage);
        w.System<ForkRulesInfo>().Send(r.Player, true);
    }
}
