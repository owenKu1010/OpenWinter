using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Talking to a cohort without PRC8's conversation (a fork addition, docs/COHORT.md): under the new system a player who
/// talks to a cohort of its own gets the notify "cohort" for the client's window instead of PRC8's
/// prc_ai_coh_conv opening prc_cohort_convo. Spells, feats and items are ordered as any companion's (the radial
/// menu, party control); the follow distance, lock help and the like by "hench-state". Here: identifying, stealth,
/// guarding and parting.
/// </summary>
public static class ForkCohortTalk
{
    public const string System = "COHORT";
    /// <summary>PRC8 knows its cohorts by this tag (its conversation script hangs on a virtual event, not on the creature's own).</summary>
    public const string CohortTag = "prc_cohort";
    /// <summary>x2 henchman AI: 0 no stealth, 1 always, 2 until the next fight.</summary>
    public const string StealthLocal = "X2_HENCH_STEALTH_MODE";
    /// <summary>NW_ASC_MODE_DEFEND_MASTER of the associate AI's switches.</summary>
    public const int DefendMaster = 0x04000000;

    static Creature Own(Creature player) => FamiliarPossession.Own(player);

    static bool Mine(World w, Creature player, Creature? c) =>
        ForkSystems.On(w, System) && c is { IsDestroyed: false, IsPC: false, Area: not null }
        && c.Master == Own(player).Id && c.AssociateType == AssociateService.Henchman
        && c.Tag.Equals(CohortTag, StringComparison.OrdinalIgnoreCase);

    /// <summary>A player talks to a creature: true when it is its cohort and the window took the conversation's place.</summary>
    public static bool Talk(World w, Creature player, Creature npc)
    {
        if (!Mine(w, player, npc) || npc.IsDead) return false;
        Tell(w, player, npc);
        return true;
    }

    /// <param name="tried">What was unidentified before this answer: kept in the list, now flagged.</param>
    static void Tell(World w, Creature player, Creature c, string[]? identified = null, string error = "",
        IReadOnlyList<Item>? tried = null)
    {
        int flags = c.Locals.Ints.GetValueOrDefault(AssociateRequests.StateLocal);
        w.Output?.Notify("cohort", c, new
        {
            target = c.Id,
            name = c.DisplayName(w.Resources.Talk),
            level = c.TotalLevel,
            stealth = c.Locals.Ints.GetValueOrDefault(StealthLocal),
            defend = (flags & DefendMaster) != 0,
            unidentified = Own(player).Inventory.Count(i => !i.Identified),
            // An unidentified item goes by its base item's name, as in the feedback lines.
            items = (tried ?? Own(player).Inventory.Where(i => !i.Identified).ToList()).Select(i => new
            {
                id = i.Id,
                resref = i.ResRef,
                name = w.Inventory.FeedbackName(i),
                baseItem = i.BaseItem,
                stack = i.StackSize,
                identified = i.Identified,
            }).ToArray(),
            identified = identified ?? [],
            error,
        }, player);
    }

    static Creature? Target(Request r) => r.Obj<Creature>("target") is { } c && Mine(r.World, r.Player, c) && !c.IsDead ? c : null;

    /// <summary>"cohort" { target }: asks for the window's facts.</summary>
    [ClientRequest("cohort")]
    static void Ask(Request r)
    {
        if (Target(r) is { } c) Tell(r.World, r.Player, c);
    }

    /// <summary>"cohort-identify" { target }: the cohort tries its Lore on what its master carries; the answer names what it knew.</summary>
    [ClientRequest("cohort-identify")]
    static void Identify(Request r)
    {
        if (Target(r) is not { } c) return;
        var skills = r.World.System<SkillSystem>();
        var tried = Own(r.Player).Inventory.Where(i => !i.Identified).ToList();
        var known = tried.Where(i => skills.TryIdentify(c, i)).Select(i => i.Name.Resolve(r.World.Resources.Talk)).ToArray();
        Tell(r.World, r.Player, c, known, tried: tried);
    }

    /// <summary>"cohort-tactics" { target, stealth (0, 1, 2), defend (bool) }: either or both.</summary>
    [ClientRequest("cohort-tactics")]
    static void Tactics(Request r)
    {
        if (Target(r) is not { } c) return;
        if (r.Element("stealth") is { ValueKind: JsonValueKind.Number } s && s.GetInt32() is >= 0 and <= 2 and var mode)
        {
            c.Locals.Ints[StealthLocal] = mode;
            c.Locals.Touch(StealthLocal);
            c.Actions.Clear();
            if (mode == 0) AbilityRequests.SetMode(r.World, c, AbilityRequests.ModeStealth, false);
        }
        if (r.Element("defend") is { ValueKind: JsonValueKind.True or JsonValueKind.False } d)
        {
            int v = c.Locals.Ints.GetValueOrDefault(AssociateRequests.StateLocal);
            c.Locals.Ints[AssociateRequests.StateLocal] = d.GetBoolean() ? v | DefendMaster : v & ~DefendMaster;
            c.Locals.Touch(AssociateRequests.StateLocal);
        }
        Tell(r.World, r.Player, c);
    }

    /// <summary>
    /// "cohort-dismiss" { target }: the cohort hands over what it carries and leaves. When its master can't take
    /// something it stays (nothing is lost) and the answer says so.
    /// </summary>
    [ClientRequest("cohort-dismiss")]
    static void Dismiss(Request r)
    {
        if (Target(r) is not { } c) return;
        var w = r.World;
        var master = Own(r.Player);
        if (c.InCombat || master.InCombat) { Tell(w, r.Player, c, error: "Not in combat."); return; }
        foreach (var item in c.Equipment.Values.Concat(c.Inventory).Where(i => i.Droppable).ToList())
            if (w.Inventory.MoveTo(item, master, actor: master) == null)
            {
                Tell(w, r.Player, c, error: "You have no room for what your cohort carries.");
                return;
            }
        AssociateService.Remove(w, master, c);
        w.Output?.Notify("cohort-gone", master, new { target = c.Id }, r.Player);
        w.Destroy(c);
    }
}
