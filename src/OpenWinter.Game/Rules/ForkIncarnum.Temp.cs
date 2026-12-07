using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 677 E (the incarnum invocations, Magic of Incarnum): temporary essentia that stacks and runs out, each gain an
/// effect of its own (so it is saved, expires and can be dispelled), and invocations that essentia is invested in as in an
/// incarnum feat: once a day, held for 24 hours (a rest frees it).
/// </summary>
public static partial class ForkIncarnum
{
    /// <summary>The mark (effect string 3) of a gain of temporary essentia; its second number is how much.</summary>
    public const string TempMark = "OW_ESSENTIA_TEMP";

    /// <summary>An effect that gives temporary essentia; apply it for as long as the essentia lasts.</summary>
    public static Effect TempEffect(World w, int amount)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical, SpellId = -1 };
        e.Ints[0] = 0;   // no icon of its own
        e.Ints[1] = Math.Max(0, amount);
        e.Strings[3] = TempMark;
        return e;
    }

    public static void AddTemp(World w, Creature c, int amount, float seconds)
    {
        if (amount <= 0 || seconds <= 0) return;
        var e = TempEffect(w, amount);
        e.Creator = c.Id;
        w.System<EffectSystem>().Apply(e, EffectConstants.Of(w).Temporary, c, seconds);
        w.MarkChanged(c);
    }

    static int StackedTemp(Creature c) => c.Effects.Where(e => e.Strings.Length > 3 && e.Strings[3] == TempMark).Sum(e => e.Ints[1]);

    /// <summary>A gain has gone: what was invested must fit the smaller pool.</summary>
    internal static void TempRemoved(World w, Effect e, GameObject target)
    {
        if (target is Creature c && e.Strings.Length > 3 && e.Strings[3] == TempMark)
            w.After(0, () => { Trim(w, c); w.MarkChanged(c); });
    }

    // ------------------------------------------------------------------ invocations as receptacles

    /// <summary>The name essentia is invested in an invocation by.</summary>
    public static string InvocationContainer(int spell) => "I" + spell;

    public static int InvestedInInvocation(Creature c, int spell) => Others(c).GetValueOrDefault(InvocationContainer(spell));

    /// <summary>What an invocation does at once when essentia goes into it while it runs (spell, then the handler): its own code registers here.</summary>
    public static readonly Dictionary<int, Action<World, Creature, int>> InvocationInvest = [];

    /// <summary>The known invocations essentia can go into: fork_invocation rows with Essentia 1.</summary>
    static IEnumerable<(string Container, string Name, int Capacity)> InvocationContainers(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkInvocations.InvocationTable);
        if (t.ColumnIndex("Essentia") < 0 || !ForkInvocations.On(w)) yield break;
        var marked = new HashSet<int>();
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Essentia", 0) == 1 && ForkInvocations.SpellOfRow(t, r) is > 0 and var spell) marked.Add(spell);
        if (marked.Count == 0) yield break;
        var spells = w.Resources.TwoDA("spells");
        foreach (var known in PrcKnownLearning.Known(w, c, ForkInvocationsClass.Warlock))
            if (marked.Contains(known.Spell))
                yield return (InvocationContainer(known.Spell), w.Resources.TlkString((uint)spells.GetInt(known.Spell, "Name", 0)), OtherCapacity(w, c));
    }
}
