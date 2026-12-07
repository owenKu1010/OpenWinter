using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 4 (CPsi Brain Lock-style death, "can only be raised by resurrection-class effects"): a corpse the death source has marked can come back only by a spell on the
/// resurrection list. Both rule sets. A script marks the creature (OW_DeathRaiseOnly, before or after it dies; kept in the int local <see cref="Local"/>, saved with it); every
/// resurrection effect (EffectResurrection, through <see cref="CreatureRules.ResurrectionRefused"/>) from a spell not on the list does nothing to it; a spell that is on the list raises it and clears the mark.
/// The list is fork_raiseclass.2da (column Spell); without a row, the spells whose spells.2da label is Resurrection, True Resurrection, Miracle or Wish count (PHB 3.5: raise dead and reincarnate can't
/// bring back such a soul; resurrection, true resurrection, miracle and wish can).
/// </summary>
public static class ForkDeathSource
{
    public const string Local = "OW_RAISE_ONLY", Table = "fork_raiseclass";

    public static bool Marked(GameObject? o) => o is Creature c && c.Locals.Ints.GetValueOrDefault(Local) > 0;

    public static void Mark(Creature c, bool on)
    {
        if (on) c.Locals.Ints[Local] = 1; else c.Locals.Ints.Remove(Local);
        c.Locals.Touch(Local);
    }

    /// <summary>Whether the spell is of the resurrection class (<see cref="Table"/>, else by label).</summary>
    public static bool IsRaiseClass(World w, int spell)
    {
        if (spell < 0) return false;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return true;
        if (t.RowCount > 0) return false;
        string label = w.Resources.TwoDA("spells").Get(spell, "Label").Replace("_", "").Replace(" ", "");
        return label.Contains("Resurrection", StringComparison.OrdinalIgnoreCase) || label.Equals("Miracle", StringComparison.OrdinalIgnoreCase)
            || label.Equals("Wish", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a resurrection effect from this spell fails on the target (-1 spell: not a spell at all; a mark takes it too).</summary>
    public static bool Refuses(World w, GameObject target, int spell) => Marked(target) && !IsRaiseClass(w, spell);

    /// <summary>The corpse came back: the mark goes.</summary>
    public static void Raised(GameObject target)
    {
        if (target is Creature c && c.Locals.Ints.Remove(Local)) c.Locals.Touch(Local);
    }

    /// <summary>DeathRaiseOnly (push the creature, 1 or 0; pops OW_YES, then 1 when it is marked).</summary>
    [NwnxFunc("OpenWinter", "DeathRaiseOnly")]
    static void Call(NwnxCall n)
    {
        int on = n.PopInt();
        if (n.PopObject<Creature>() is { } c) { if (on >= 0) Mark(c, on != 0); n.Push(Marked(c) ? 1 : 0); }
        else n.Push(0);
    }

    /// <summary>SpellRaises (push the spell; pops 1 when it is of the resurrection class).</summary>
    [NwnxFunc("OpenWinter", "SpellRaises")]
    static void SpellCall(NwnxCall n) => n.Push(IsRaiseClass(n.World, n.PopInt()) ? 1 : 0);
}
