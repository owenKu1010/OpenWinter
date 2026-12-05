using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Special grapple actions a module lists (request 88: a mind flayer's Extract, MM p.187). fork_grappleaction.2da:
/// Label (what scripts ask for), Name (dialog.tlk strref, for menus), Feat (the holder must have it; blank = anyone),
/// Script (runs on the holder, the one it holds on the holder's local object <see cref="GrappleActionHeldLocal"/>),
/// NeedsPin (1: only on one the holder has pinned), Limbs (the holder's local int <see cref="GrappleLimbsLocal"/> must
/// be at least this: tentacles attached, counted by the creature's own scripts), Action (a <see cref="TurnEconomy"/>
/// number; blank = standard). Before it the event OW_ON_GRAPPLE_ACTION_BEFORE runs (ACTION, HOLDER, HELD; SkipEvent
/// stops it: Mind Blank, a Chaos Shield's Will save), after it OW_ON_GRAPPLE_ACTION_AFTER. Tabletop grapple only.
/// </summary>
public sealed partial class CombatSystem
{
    public const string GrappleActionTable = "fork_grappleaction", GrappleActionHeldLocal = "OW_GRAPPLE_ACTION_HELD", GrappleLimbsLocal = "OW_GRAPPLE_LIMBS";
    public const int GrappleActionOldEngine = 0, GrappleActionDone = 1, GrappleActionStopped = 2,
        GrappleActionNoRow = -1, GrappleActionNotGrappling = -2, GrappleActionNoFeat = -3, GrappleActionNoPin = -4, GrappleActionNoLimbs = -5;

    /// <summary>The fork_grappleaction.2da row with this label, or -1.</summary>
    public int GrappleActionRow(string label)
    {
        var t = _world.Resources.TwoDA(GrappleActionTable);
        for (int i = 0; i < t.RowCount; i++)
            if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>
    /// <paramref name="holder"/> does the special grapple action <paramref name="label"/> to the one it holds (the one it
    /// has pinned first). 1 done, 2 an event subscriber stopped it, 0 the old engine's grapple is in use, negative when it
    /// can't: -1 no such row, -2 not grappling, -3 lacks the feat, -4 needs a pin, -5 too few limbs attached.
    /// </summary>
    public int GrappleAction(Creature holder, string label)
    {
        if (!GrappleReplaced) return GrappleActionOldEngine;
        int row = GrappleActionRow(label);
        if (row < 0) return GrappleActionNoRow;
        var held = Pinning(holder) ?? GrappleHeldBy(holder) ?? GrapplePartners(holder).FirstOrDefault();
        if (held == null || holder.IsDead) return GrappleActionNotGrappling;
        var t = _world.Resources.TwoDA(GrappleActionTable);
        int feat = t.GetInt(row, "Feat", -1);
        if (feat >= 0 && !CreatureRules.HasFeat(_world, holder, feat, ignoreUses: true)) return GrappleActionNoFeat;
        if (t.GetInt(row, "NeedsPin", 0) == 1 && PinnedBy(held) != holder) return GrappleActionNoPin;
        int limbs = Math.Max(holder.Locals.Ints.GetValueOrDefault(GrappleLimbsLocal), _grapples.TryGetValue(holder.Id, out var own) ? own.Grab?.Limbs ?? 0 : 0);   // a script's count, or the fork_grab row's Limbs
        if (limbs < t.GetInt(row, "Limbs", 0)) return GrappleActionNoLimbs;
        var ev = GrappleEvent("OW_ON_GRAPPLE_ACTION", holder, held)?.Add("ACTION", label);
        if (ev?.Before() == true) return GrappleActionStopped;
        TurnEconomy.Note(_world, holder, t.GetInt(row, "Action", TurnEconomy.Standard));
        if (t.Get(row, "Script") is { Length: > 0 } script && script != "****" && _world.Scripts != null)
        {
            holder.Locals.Objects[GrappleActionHeldLocal] = held.Id;
            _world.Scripts.Run(script, holder.Id);
            holder.Locals.Objects.Remove(GrappleActionHeldLocal);
        }
        ev?.After();
        return GrappleActionDone;
    }
}
