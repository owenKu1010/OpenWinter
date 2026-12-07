using OpenWinter.Game.Combat;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_feataction.2da: the action a feat takes to use, for feats the module's data adds (a fork addition, tabletop
/// rules only). Columns: Feat, Sub (the sub-radial choice, **** for the feat itself or any choice without a row of
/// its own), Cost (Standard, Move, Swift, Immediate, Free or FullRound), and optionally Local and LocalCost: while
/// the user has that local int set, the feat costs LocalCost instead. The local is read as the feat is used, before
/// its script runs. LocalFeat (接口 217): while the user has that feat, the feat costs LocalCost too, whatever the local.
/// Bands (request 461, 6): "Move@14;Swift@18", the cost from that level of Class (all levels when it is empty) on.
/// PerRound (接口 217): how many times a round the feat may be used at once (free, swift, immediate); **** for no limit.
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
    /// <summary>Followed by the feat: the times it was used at once this round (cleared at each round's start).</summary>
    public const string RoundPrefix = "OW_FEAT_ROUND_";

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
        // Request 643: a quickened breath weapon.
        if (feat >= 0 && ForkQuickBreath.Applies(w, c, sub > 0 ? sub : w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1))) return TurnEconomy.Swift;
        int row = Row(w, feat, sub);
        if (row < 0) return TurnEconomy.None;
        var t = w.Resources.TwoDA(Table);
        bool other = t.Get(row, "Local") is { Length: > 0 } local && c.Locals.Ints.GetValueOrDefault(local) != 0
            || t.GetInt(row, "LocalFeat", -1) is int alt and >= 0 && CreatureRules.OwnsFeat(w, c, alt);
        if (other && CostNamed(t.Get(row, "LocalCost")) is not TurnEconomy.None and var cheaper) return cheaper;
        int cost = CostNamed(t.Get(row, "Cost"));
        // Request 461, 6: optional Bands, "Move@14;Swift@18": from that level of Class (empty: all the creature's levels) the feat costs that action instead.
        if (t.Get(row, "Bands") is { Length: > 0 } bands && bands != "****")
        {
            int level = t.GetInt(row, "Class", -1) is >= 0 and var cls ? CreatureRules.ClassLevel(c, cls) : c.TotalLevel, at = int.MinValue;
            foreach (var part in bands.Split(';', ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var pair = part.Split('@', StringSplitOptions.TrimEntries);
                if (pair.Length == 2 && int.TryParse(pair[1], out int from) && from <= level && from >= at && CostNamed(pair[0]) is not TurnEconomy.None and var banded)
                { cost = banded; at = from; }
            }
        }
        return cost;
    }

    /// <summary>How many times a round the feat may be used at once, or null for no limit.</summary>
    public static int? PerRound(World w, int feat, int sub)
    {
        int row = Row(w, feat, sub);
        return row >= 0 && w.Resources.TwoDA(Table).GetInt(row, "PerRound", -1) is int n and >= 0 ? n : null;
    }

    /// <summary>The table's row for the feat and choice: its own, else the feat's; -1 when none (or the rules are classic).</summary>
    static int Row(World w, int feat, int sub)
    {
        if (feat < 0 || !ForkClassRules.Pnp(w)) return -1;
        var t = w.Resources.TwoDA(Table);
        int any = -1, own = -1;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Feat", -1) != feat) continue;
            int rowSub = t.GetInt(i, "Sub", -1);
            if (rowSub < 0) { if (any < 0) any = i; }
            else if (rowSub == sub && own < 0) own = i;
        }
        return own >= 0 ? own : any;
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
        if (Refusal(w, c, feat, sub, cost) is { } why)
        {
            if (c.IsPC && why.Length > 0) w.Output?.SendMessage(c, why);
            return true;
        }
        var action = new UseFeatAction { Feat = feat, SubFeat = sub, Target = target, TargetLocation = location, CostOverride = cost, AtOnce = true };
        // The action goes first: a script that reads the round's flags sees it taken.
        TurnEconomy.Note(w, c, cost);
        string times = RoundPrefix + feat;
        c.Locals.Ints[times] = c.Locals.Ints.GetValueOrDefault(times) + 1;
        Run(w, c, action, 0, () =>
        {
            // Stopped before it began (an event subscriber skipped it, or the creature could not act): the action comes back.
            if (cost != TurnEconomy.Free && !action.Started) c.Locals.Ints.Remove(Flag(cost));
            if (!action.Started) c.Locals.Ints[times] = Math.Max(0, c.Locals.Ints.GetValueOrDefault(times) - 1);
        });
        return true;
    }

    static string Flag(int cost) => cost == TurnEconomy.Swift ? "OW_SwiftActionUsed" : "OW_ImmediateActionUsed";

    /// <summary>Why the feat cannot be used at once now, or null. An empty reason is a silent refusal.</summary>
    static string? Refusal(World w, Creature c, int feat, int sub, int cost)
    {
        if (c.IsDead || c.Area == null) return "";
        if (!CreatureRules.HasFeat(w, c, feat))
            return CreatureRules.OwnsFeat(w, c, feat) ? "You have no uses of that feat left." : "";
        if (PerRound(w, feat, sub) is int limit && c.Locals.Ints.GetValueOrDefault(RoundPrefix + feat) >= limit)
            return "You have used that as often as you can this round.";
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
