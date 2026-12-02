using OpenWinter.Game.Combat;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_feataction.2da: the action a feat takes to use, for feats the module's data adds (a fork addition, tabletop
/// rules only). Columns: Feat, Sub (the sub-radial choice, **** for the feat itself or any choice without a row of
/// its own), Cost (Standard, Move, Swift, Immediate, Free or FullRound), and optionally Local and LocalCost: while
/// the user has that local int set, the feat costs LocalCost instead. The local is read as the feat is used, before
/// its script runs.
/// <para>
/// A free, swift or immediate feat is not queued and does not interrupt what the creature is doing: the action is
/// taken off the round and the feat happens at once, from the player's bar and from ActionUseFeat alike. When the
/// round has no such action left it is refused and no use is spent. An immediate one can be used while turn-based
/// combat holds the creature (another's turn); a free or swift one cannot. The other costs are queued as before and
/// take that action when they start.
/// </para>
/// Under the classic rules the table is not read.
/// </summary>
public static class ForkFeatActions
{
    public const string Table = "fork_feataction";

    /// <summary>A cost's name in the table, as <see cref="TurnEconomy"/> numbers them; 0 for anything else.</summary>
    public static int CostNamed(string name) => name.Trim().ToLowerInvariant() switch
    {
        "standard" => TurnEconomy.Standard,
        "move" => TurnEconomy.Move,
        "swift" => TurnEconomy.Swift,
        "immediate" => TurnEconomy.Immediate,
        "free" => TurnEconomy.Free,
        "fullround" or "full-round" or "full" => TurnEconomy.FullRound,
        _ => TurnEconomy.None,
    };

    /// <summary>What using the feat costs this creature right now, or 0 when the table has nothing on it (or the rules are classic).</summary>
    public static int Cost(World w, Creature c, int feat, int sub)
    {
        if (feat < 0 || !ForkClassRules.Pnp(w)) return TurnEconomy.None;
        var t = w.Resources.TwoDA(Table);
        int any = -1, own = -1;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Feat", -1) != feat) continue;
            int rowSub = t.GetInt(i, "Sub", -1);
            if (rowSub < 0) { if (any < 0) any = i; }
            else if (rowSub == sub && own < 0) own = i;
        }
        int row = own >= 0 ? own : any;
        if (row < 0) return TurnEconomy.None;
        if (t.Get(row, "Local") is { Length: > 0 } local && c.Locals.Ints.GetValueOrDefault(local) != 0
            && CostNamed(t.Get(row, "LocalCost")) is not TurnEconomy.None and var other) return other;
        return CostNamed(t.Get(row, "Cost"));
    }

    /// <summary>A cost that does not wait its turn in the action queue.</summary>
    public static bool AtOnce(int cost) => cost is TurnEconomy.Free or TurnEconomy.Swift or TurnEconomy.Immediate;

    /// <summary>
    /// Uses a feat whose cost is free, swift or immediate, at once. True when the feat is one of those (used or
    /// refused); false for every other feat, which the caller queues.
    /// </summary>
    public static bool Use(World w, Creature c, int feat, int sub, uint target, Location location)
    {
        int cost = Cost(w, c, feat, sub);
        if (!AtOnce(cost) || UseFeatAction.IsMeleeFeat(w, feat)) return false;
        if (Refusal(w, c, feat, cost) is { } why)
        {
            if (c.IsPC && why.Length > 0) w.Output?.SendMessage(c, why);
            return true;
        }
        var action = new UseFeatAction { Feat = feat, SubFeat = sub, Target = target, TargetLocation = location, CostOverride = cost, AtOnce = true };
        // The action goes first: a script that reads the round's flags sees it taken.
        TurnEconomy.Note(w, c, cost);
        Run(w, c, action, 0, () =>
        {
            // Stopped before it began (an event subscriber skipped it, or the creature could not act): the action comes back.
            if (cost != TurnEconomy.Free && !action.Started) c.Locals.Ints.Remove(Flag(cost));
        });
        return true;
    }

    static string Flag(int cost) => cost == TurnEconomy.Swift ? "OW_SwiftActionUsed" : "OW_ImmediateActionUsed";

    /// <summary>Why the feat cannot be used at once now, or null. An empty reason is a silent refusal.</summary>
    static string? Refusal(World w, Creature c, int feat, int cost)
    {
        if (c.IsDead || c.Area == null) return "";
        if (!CreatureRules.HasFeat(w, c, feat))
            return CreatureRules.OwnsFeat(w, c, feat) ? "You have no uses of that feat left." : "";
        if (cost != TurnEconomy.Immediate && w.ActGates.Ask(c).HasFlag(ActHold.Hold)) return "It is not your turn: only an immediate action can be taken now.";
        return TurnEconomy.Check(w, c, cost, pnp: true);
    }

    /// <summary>Steps an action outside the queue until it ends; a feat's spell is cast instantly, so this is a step or two.</summary>
    static void Run(World w, Creature c, UseFeatAction action, int tries, Action failed)
    {
        for (int i = 0; i < 4; i++)
        {
            ActionStatus s;
            using (w.Acting(c)) s = action.Step(w, c, 0f);
            if (s == ActionStatus.Failed) { failed(); return; }
            if (s != ActionStatus.InProgress) return;
        }
        if (tries >= 20 || c.IsDestroyed) { action.Cancel(w, c); return; }
        w.After(0.1, () => Run(w, c, action, tries + 1, failed), persist: false);
    }
}
