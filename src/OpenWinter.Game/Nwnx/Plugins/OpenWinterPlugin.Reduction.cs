using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>What overcomes a damage reduction a script makes (request 7).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// ReductionBypass (push the text, then a damage reduction effect or item property; pops the result, then the effect
    /// or property): a copy that, by the book, is overcome by what the text says (ForkReduction.WithBypass: "good+silver",
    /// "coldiron|good", "-" for nothing, "" back to its power). 1 written; -1 not a damage reduction; -2 the text can't
    /// be read. When it isn't written, what was pushed comes back as it was.
    /// </summary>
    [NwnxFunc("OpenWinter", "ReductionBypass")]
    static void ReductionBypass(NwnxCall n)
    {
        var pushed = n.Args.Pop();
        string text = n.PopString().Trim();
        var (copy, result) = pushed?.Value is { } value ? ForkReduction.WithBypass(n.World, value, text) : (null, ForkReduction.BypassNotReduction);
        n.Push(copy switch
        {
            Effect e => new NwnxValue(NwnxType.Effect, e),
            ItemProperty ip => new NwnxValue(NwnxType.ItemProperty, ip),
            _ => pushed ?? new NwnxValue(NwnxType.Effect, new Effect()),
        });
        n.Push(result);
    }
}
