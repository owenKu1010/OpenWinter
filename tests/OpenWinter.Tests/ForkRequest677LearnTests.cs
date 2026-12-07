using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 677 I: an invocation PRC8 has no row for can be learnt and traded.</summary>
public class ForkRequest677LearnTests
{
    [DataFact]
    public void ANativeInvocationIsOfferedLearntAndKnown()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var c = session.Creature!;
        var source = new MemorySource("r677i");
        void Set(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text));
        Set("cls_inv", "    SpellID Level FeatID IPFeatID\r\n0   100 1 5000 6000\r\n");
        Set("cls_invkn", "    InvocationKnown MaxInvocationLevel\r\n0   1 1\r\n");
        Set(ForkInvocations.InvocationTable, "    Label Class Grade SpellLevel Kind Spell PrcSpell Pending\r\n0   Drain 112 1 2 0 21258 **** ****\r\n1   Later 112 1 2 0 21250 **** 1\r\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = PrcKnownLearning.Warlock, Level = 1 });
        w.Module.Locals.Ints[ForkSystems.Variable(ForkInvocations.System)] = ForkSystems.New;

        var offer = PrcKnownLearning.Offer(w, c, c, PrcKnownLearning.Warlock)!;
        Assert.Contains(offer.Choices, p => p.Spell == 21258);
        Assert.DoesNotContain(offer.Choices, p => p.Spell == 21250);          // pending
        Assert.True(PrcKnownLearning.Learn(w, c, PrcKnownLearning.Warlock, [21258]));
        Assert.Contains(PrcKnownLearning.Known(w, c, PrcKnownLearning.Warlock), k => k.Spell == 21258);
        Assert.Equal(1, PrcKnownLearning.Replace(w, c, PrcKnownLearning.Warlock, 21258, 100));
        Assert.DoesNotContain(PrcKnownLearning.Known(w, c, PrcKnownLearning.Warlock), k => k.Spell == 21258);
    }
}
