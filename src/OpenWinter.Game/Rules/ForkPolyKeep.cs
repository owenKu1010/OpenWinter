using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 22 (XPH Metamorphosis, "keeps its psionic abilities"): a creature whose int local <see cref="Local"/> is above 0 keeps its spellbook and power list while polymorphed: its casts and manifestations
/// go through as when it had no form (a polymorphed player is otherwise refused them; a polymorphed non-player casts them free of cost), spending slots and power points as usual. Both rule sets.
/// OW_PolymorphKeepsPowers sets and reads it; an effect or a script that polymorphs the creature clears it when the form ends (the script's job, as the power's duration is). A possessor that keeps its own mind in its host
/// (Magic Jar, Possessing Mastery: <see cref="Players.ForkPossession.MindLocal"/>) already keeps its mental scores; nothing else was missing for that half of the request.
/// </summary>
public static class ForkPolyKeep
{
    public const string Local = "OW_POLY_KEEPS";

    public static bool Keeps(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) > 0 || c.PolymorphForm?.Shift != null;   // request 657

    /// <summary>PolymorphKeepsPowers (push the creature, 1 or 0 or -1 to ask; pops 1 while it keeps them).</summary>
    [NwnxFunc("OpenWinter", "PolymorphKeepsPowers")]
    static void Call(NwnxCall n)
    {
        int on = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(0); return; }
        if (on >= 0) { if (on > 0) c.Locals.Ints[Local] = 1; else c.Locals.Ints.Remove(Local); c.Locals.Touch(Local); }
        n.Push(Keeps(c) ? 1 : 0);
    }
}
