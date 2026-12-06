using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The small requests of the Customize Character window (request 459, second batch; docs/FORK_API.md): the deity, visual effects, the
/// sheath and quiver model, identifying what is picked up. Each acts on the player's own creature or one of its associates
/// ("target"); a refusal is a message line. The "ccoh-misc" notify follows every request with the target's state.
/// </summary>
static class CcohMiscRequests
{
    [ClientRequest("deity-set")]
    static void Deity(Request r)
    {
        var target = r.Obj<Creature>("target");
        if (!ForkCcohMisc.SetDeity(r.World, r.Player, target, r.Str("name"))) Refuse(r, "That deity cannot be set.");
        Send(r, target);
    }

    [ClientRequest("vfx-toggle")]
    static void VfxToggle(Request r)
    {
        var target = r.Obj<Creature>("target");
        if (ForkCcohMisc.ToggleVfx(r.World, r.Player, target, r.Int("vfx"), r.Bool("supernatural")) < 0) Refuse(r, "That effect cannot be set.");
        Send(r, target);
    }

    [ClientRequest("vfx-clear")]
    static void VfxClear(Request r)
    {
        var target = r.Obj<Creature>("target");
        if (ForkCcohMisc.ClearVfx(r.World, r.Player, target) < 0) Refuse(r, "That effect cannot be set.");
        Send(r, target);
    }

    /// <summary>scabbard-set { target, baseItem (-1 the default for any weapon), onEquip, onUnequip, noAmmoEquip, noAmmoUnequip (wings numbers, -1 leaves them), clear }.</summary>
    [ClientRequest("scabbard-set")]
    static void Scabbard(Request r)
    {
        var target = r.Obj<Creature>("target");
        var s = new ForkCcohMisc.Scabbard(r.Int("onEquip", -1), r.Int("onUnequip", -1), r.Int("noAmmoEquip", -1), r.Int("noAmmoUnequip", -1));
        if (!ForkCcohMisc.SetScabbard(r.World, r.Player, target, r.Int("baseItem", -1), s, r.Bool("clear"))) Refuse(r, "That sheath cannot be set.");
        Send(r, target);
    }

    /// <summary>autoident-set { on }: whether what the player picks up is identified at once (theirs; the module's when never set).</summary>
    [ClientRequest("autoident-set")]
    static void AutoIdentify(Request r)
    {
        ForkCcohMisc.SetAutoIdentify(r.Player, r.Bool("on"));
        Send(r, r.Player);
    }

    /// <summary>ccoh-misc-list { target }: asks for the state without changing anything.</summary>
    [ClientRequest("ccoh-misc-list")]
    static void List(Request r) => Send(r, r.Obj<Creature>("target") ?? r.Player);

    static void Refuse(Request r, string text) => r.World.Output?.SendMessage(r.Player, text);

    static void Send(Request r, Creature? target)
    {
        if (ForkCcohMisc.Mine(r.World, r.Player, target) is not { } c) return;
        var scabbards = c.Locals.Strings.Where(x => x.Key.StartsWith(ForkCcohMisc.ScabbardLocal, StringComparison.Ordinal))
            .Select(x => new { baseItem = x.Key == ForkCcohMisc.ScabbardDefault ? -1 : int.TryParse(x.Key[ForkCcohMisc.ScabbardLocal.Length..], out int b) ? b : -2, setting = x.Value })
            .Where(x => x.baseItem != -2).ToList();
        r.World.Output?.Notify("ccoh-misc", c, new
        {
            target = c.Id, deity = c.Deity, vfx = ForkCcohMisc.Vfx(c), wings = c.Wings, scabbards,
            autoIdentify = ForkCcohMisc.AutoIdentify(r.World, r.Player),
        }, r.Player);
    }
}
