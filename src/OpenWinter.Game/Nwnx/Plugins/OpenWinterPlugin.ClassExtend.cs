using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Class features past the class's table (fork_classextend.2da, request 226), asked and settled by scripts.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// ClassExtend (push the creature, the class row, the Effect label; pops the status, then the number): status 2
    /// under the classic rules, without the table or without a row of that class and Effect.
    /// </summary>
    [NwnxFunc("OpenWinter", "ClassExtend")]
    static void ClassExtend(NwnxCall n)
    {
        string effect = n.PopString();
        int cls = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? ForkClassExtend.Value(n.World, c, cls, effect) : null);
    }

    /// <summary>ClassExtendOwed (push the creature, the class row, the Effect label; pops the status, then the picks still owed).</summary>
    [NwnxFunc("OpenWinter", "ClassExtendOwed")]
    static void ClassExtendOwed(NwnxCall n)
    {
        string effect = n.PopString();
        int cls = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c && ForkClassExtend.Active(n.World) ? ForkClassExtend.OwedPicks(c, cls, effect) : null);
    }

    /// <summary>ClassExtendPick (push the creature, the class row, the feat; pops 1 taken, 2 not allowed, -1 nothing owed, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "ClassExtendPick")]
    static void ClassExtendPick(NwnxCall n)
    {
        int feat = n.PopInt();
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkClassExtend.PickBonusFeat(n.World, c, cls, feat) : -2);
    }

    /// <summary>ClassExtendPaid (push the creature, the class row, the Effect label; pops 1 one pick settled, -1 nothing owed, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "ClassExtendPaid")]
    static void ClassExtendPaid(NwnxCall n)
    {
        string effect = n.PopString();
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkClassExtend.Paid(n.World, c, cls, effect) : -2);
    }

    /// <summary>ClassDCLevel (push the creature, the class row; pops the status, then the level): status 2 for not a creature.</summary>
    [NwnxFunc("OpenWinter", "ClassDCLevel")]
    static void ClassDCLevel(NwnxCall n)
    {
        int cls = n.PopInt();
        Answer(n, n.PopObject<Creature>() is { } c ? ForkClassExtend.DCLevel(n.World, c, cls) : null);
    }

    /// <summary>LanguageOwed (push the creature; pops the bonus languages its classes still owe it, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "LanguageOwed")]
    static void LanguageOwed(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkClassCounts.LanguagesOwed(n.World, c) : -2);

    /// <summary>LanguagePaid (push the creature; one owed language was given: pops 1 done, -1 none was owed, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "LanguagePaid")]
    static void LanguagePaid(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkClassCounts.LanguagePaid(n.World, c) : -2);
}
