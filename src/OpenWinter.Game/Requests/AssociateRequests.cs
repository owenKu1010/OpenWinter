using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Orders from an associate's own radial menu (and its party portrait's): { target, command = ASSOCIATE_COMMAND_* }.
/// Only the requesting player's own associate can be ordered, and only with a command its radial offers
/// (docs/ASSOCIATE_COMMANDS.md); the client cannot name another master.
/// </summary>
static class AssociateRequests
{
    /// <summary>The local the original's associate AI keeps the master's switches in (x0_i0_assoc: NW_ASC_*).</summary>
    public const string StateLocal = "NW_ASSOCIATE_MASTER";
    public const int Distance = 0x07, HealAt = 0x38, Busy = 0x40000000;
    // The switches C's henchman window offers (request 459 batch 3): the original's numbers.
    static readonly int[] Switches = { 0x8000, 0x200, 0x4000, 0x80, 0x100 };

    static bool Own(Request r, Creature c) => c.Master == r.Player.Id && c.AssociateType != 0 && !c.IsDestroyed && c.Area != null;

    static void Tell(Request r, Creature c)
    {
        int v = c.Locals.Ints.GetValueOrDefault(StateLocal);
        r.World.Output?.Notify("hench-states", c, new
        {
            target = c.Id,
            flags = new Dictionary<string, bool>
            {
                ["ranged"] = (v & 0x8000) != 0, ["retryLocks"] = (v & 0x200) != 0, ["disarmTraps"] = (v & 0x4000) != 0,
                ["search"] = (v & 0x80) != 0, ["stealth"] = (v & 0x100) != 0, ["busy"] = (v & Busy) != 0,
            },
            distance = (v & 0x01) != 0 ? 2 : (v & 0x02) != 0 ? 4 : (v & 0x04) != 0 ? 6 : 0,
            healAt = (v & 0x08) != 0 ? 75 : (v & 0x10) != 0 ? 50 : (v & 0x20) != 0 ? 25 : 0,
        }, r.Player);
    }

    /// <summary>
    /// "hench-state" { target, flag, on }: sets one of the associate AI's switches (an NW_ASC_* number: 0x8000 ranged weapons, 0x200 retry
    /// locks, 0x4000 disarm traps, 0x80 search, 0x100 stealth; 1/2/4 follow distance 2/4/6 m and 8/0x10/0x20 heal at 75/50/25 %, each
    /// group exclusive; 0x40000000 busy, which only clears). Only the player's own associate. Answers "hench-states".
    /// </summary>
    [ClientRequest("hench-state")]
    static void State(Request r)
    {
        if (r.Obj<Creature>("target") is not { } c || !Own(r, c)) return;
        int flag = r.Int("flag"), v = c.Locals.Ints.GetValueOrDefault(StateLocal);
        bool on = r.Bool("on");
        if (flag == Busy) { if (!on) v &= ~Busy; }
        else if (flag is 1 or 2 or 4) v = on ? (v & ~Distance) | flag : v & ~flag;
        else if (flag is 0x08 or 0x10 or 0x20) v = on ? (v & ~HealAt) | flag : v & ~flag;
        else if (Switches.Contains(flag)) v = on ? v | flag : v & ~flag;
        else return;
        c.Locals.Ints[StateLocal] = v;
        c.Locals.Touch(StateLocal);
        Tell(r, c);
    }

    /// <summary>"hench-states" { target }: asks for the associate's switches (notify "hench-states" { target, flags, distance, healAt }).</summary>
    [ClientRequest("hench-states")]
    static void States(Request r)
    {
        if (r.Obj<Creature>("target") is { } c && Own(r, c)) Tell(r, c);
    }

    /// <summary>"hench-mode" { target, mode, on }: an action mode (ACTION_MODE_*) of the player's own associate, as the player's own "action-mode" does for the player.</summary>
    [ClientRequest("hench-mode")]
    static void Mode(Request r)
    {
        if (r.Obj<Creature>("target") is not { } c || !Own(r, c) || c.IsDead) return;
        int mode = r.Int("mode", -1);
        if (mode < 0) return;
        AbilityRequests.SetMode(r.World, c, mode, r.Bool("on"));
    }

    [ClientRequest("associate-command")]
    static void Command(Request r)
    {
        if (r.Obj<Creature>("target") is not { } associate || associate.Area == null || r.Player.Area == null) return;
        AssociateService.Command(r.World, r.Player, associate, r.Int("command"));
    }
}
