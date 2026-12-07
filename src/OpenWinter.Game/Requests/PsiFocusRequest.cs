using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 652: the client's "gain psionic focus" button (request "psi-focus"; the native class resource window). The controlled character spends a full-round action, which provokes attacks of opportunity
/// under the tabletop rules (XPH p.37), and makes the Concentration check of <see cref="PsionicFocus.Meditate"/>. Answered with the notify "psi-focus" {result}: ok, failed (the check, or a script refused),
/// focused (already), notpsionic, noaction (dead, or no full-round action left this round).
/// </summary>
public static class PsiFocusRequest
{
    public const string Ok = "ok", Failed = "failed", Focused = "focused", NotPsionic = "notpsionic", NoAction = "noaction";

    public static string Meditate(World w, Creature c)
    {
        if (c.IsDead) return NoAction;
        if (PsionicFocus.Has(c)) return Focused;
        if (!ForkPsionics.IsPsionic(w, c)) return NotPsionic;
        if (!TurnEconomy.Spend(w, c, TurnEconomy.FullRound)) return NoAction;
        if (ForkClassRules.Pnp(w) && c.InCombat) w.System<CombatSystem>().BroadcastAttackOfOpportunity(c, null);
        return !c.IsDead && PsionicFocus.Meditate(w, c) ? Ok : Failed;
    }

    [ClientRequest("psi-focus")]
    static void Request(Request r) => r.World.Output?.Notify("psi-focus", r.Player, new { result = Meditate(r.World, r.Player) }, r.Player);
}
