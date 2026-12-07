using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 779 (HoH tainted minion and tainted raver): a humanoid or monstrous humanoid with both tracks of taint that goes past severe
/// takes the template: corruption (it has died) rises a round later as a TaintedServant, depravity makes a TaintedRaver. Reads the
/// creature ints the taint rules write (OW_TAINT_LOST: 1 corruption, 2 depravity; OW_CORRUPTION; OW_DEPRAVITY).
/// </summary>
public sealed partial class ForkTemplates
{
    public const string TaintLostLocal = "OW_TAINT_LOST", TaintDoneLocal = "OW_TAINT_TEMPLATED";
    public const string TaintedServant = "TaintedServant", TaintedRaver = "TaintedRaver";

    /// <summary>The template a creature lost to taint takes, or null.</summary>
    public static string? TaintTemplate(World w, Creature c)
    {
        int lost = c.Locals.Ints.Count > 0 ? c.Locals.Ints.GetValueOrDefault(TaintLostLocal) : 0;
        if (lost is not (1 or 2) || c.Locals.Ints.ContainsKey(TaintDoneLocal) || !On(w)) return null;
        if (c.Locals.Ints.GetValueOrDefault("OW_CORRUPTION") < 1 || c.Locals.Ints.GetValueOrDefault("OW_DEPRAVITY") < 1) return null;
        if (CreatureRules.CreatureType(w, c) is not ("Humanoid" or "MonstrousHumanoid")) return null;
        return lost == 1 ? TaintedServant : TaintedRaver;
    }

    static void TaintApply(World w, Creature c, string label)
    {
        if (Apply(w, c, label) != Done) return;
        c.Locals.Ints[TaintDoneLocal] = 1;
        c.Locals.Touch(TaintDoneLocal);
    }

    /// <summary>A creature has died: one the corruption took rises a round later.</summary>
    public static void TaintDied(World w, Creature c)
    {
        if (TaintTemplate(w, c) != TaintedServant || c.Area is not { } area) return;
        var at = c.Position;
        string from = c.ResRef;
        w.After(Combat.CombatSystem.RoundSeconds, () =>
        {
            if (!c.IsPC) { Rise(w, TaintedServant, from, area, at, GameObject.InvalidId); return; }
            if (c.IsDestroyed || !c.IsDead || TaintTemplate(w, c) != TaintedServant) return;
            Rules.HitPoints.Resurrect(w, c);
            TaintApply(w, c, TaintedServant);
            c.CurrentHitPoints = CreatureRules.MaxHitPoints(w, c);
            w.MarkChanged(c);
        });
    }
}
