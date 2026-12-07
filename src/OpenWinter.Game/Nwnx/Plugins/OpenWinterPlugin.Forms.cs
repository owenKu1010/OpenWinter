using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Forms of a creature (request 363, <see cref="ForkForms"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// ShiftForm (push the creature, then the form's label, "" for its normal shape; pops 1 done, 0 not a creature,
    /// -1 no such form, -2 it is in it already, -5 classic rules, -6 a script skipped OW_ON_FORM_BEFORE).
    /// </summary>
    [NwnxFunc("OpenWinter", "ShiftForm")]
    static void ShiftForm(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkForms.Shift(n.World, c, label) : ForkForms.NotApplicable);
    }

    /// <summary>FormsAvailable (push the creature; pops the labels of the forms it may take now, ";" between, "" none or classic rules; request 612).</summary>
    [NwnxFunc("OpenWinter", "FormsAvailable")]
    static void FormsAvailable(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? ForkForms.Available(n.World, c) : "");
}
