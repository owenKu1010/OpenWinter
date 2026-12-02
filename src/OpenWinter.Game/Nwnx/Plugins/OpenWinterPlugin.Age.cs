using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Age, asked and changed by scripts (request 157); the answers are the age system's (<see cref="IAgeRules"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// Age (push the creature, then what: 0 years, 1 category, 2 physical steps, 3 mental steps, 4 ageless bits,
    /// 5 reached the end of its years; pops the status, then the number).
    /// </summary>
    [NwnxFunc("OpenWinter", "Age")]
    static void Age(NwnxCall n)
    {
        int what = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { Answer(n, null); return; }
        var info = ForkAgeRules.Of(n.World).Info(c);
        Answer(n, what switch
        {
            0 => info.Years, 1 => info.Category, 2 => info.Physical, 3 => info.Mental, 4 => info.Ageless, 5 => info.Expired ? 1 : 0,
            _ => (int?)null,
        });
    }

    /// <summary>AgeBy (push the creature, the years, whether it is magical; pops 1 done, 2 refused, -1 the years changed and nothing follows from them, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "AgeBy")]
    static void AgeBy(NwnxCall n)
    {
        bool magical = n.PopInt() != 0;
        int years = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkAgeRules.Of(n.World).AgeBy(c, years, magical) : -2);
    }

    /// <summary>MakeAgeless (push the creature, the ageless bits, the factor; pops 1 done, 2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "MakeAgeless")]
    static void SetAgeless(NwnxCall n)
    {
        float factor = n.PopFloat();
        int bits = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        ForkAgeRules.Of(n.World).SetAgeless(c, bits, factor);
        n.Push(1);
    }
}
