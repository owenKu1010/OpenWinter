using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 554: element specialization and sect spells of a limited-known-spells caster.</summary>
public class ForkElementCasterTests
{
    const int Cls = 9;

    static void Tables(World w)
    {
        var src = new MemorySource("elem554");
        void Put(string name, string body) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + body));
        Put("fork_elemcaster", $"   Class Elements Opposed\n0 {Cls} **** air:earth;earth:air;fire:water;water:fire\n");
        Put("fork_elempref", $"   Class Level P0 P1\n0 {Cls} 1 2 1\n1 {Cls} 2 2 2\n");
        Put("fork_sect", $"   Class Label Name Elements S0 S1\n0 {Cls} Rain Rain water 10 11\n1 {Cls} Eye Eye air;earth 20 21\n");
        Put("fork_spellelem", "   Spell Element\n0 30 water\n1 31 water\n2 32 earth\n3 33 air\n4 34 fire\n5 11 water\n");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
    }

    [DataFact]
    public void ASectAndElementAreChosenOnceAndLimitTheKnownSpells()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Elementer");
        var w = f.Server.World;
        var pc = session.Creature!;
        Tables(w);

        Assert.Equal("Rain:water;Eye:air,earth", ForkElementCaster.Choices(w, Cls));
        Assert.Equal(ForkElementCaster.NotElementClass, ForkElementCaster.Choose(w, pc, 1, "Rain", "water"));
        Assert.Equal(ForkElementCaster.BadSect, ForkElementCaster.Choose(w, pc, Cls, "Nope", "water"));
        Assert.Equal(ForkElementCaster.BadElement, ForkElementCaster.Choose(w, pc, Cls, "Rain", "fire"));
        Assert.False(ForkElementCaster.Barred(w, pc, Cls, 34));                    // not chosen yet: no limit
        Assert.Equal(ForkElementCaster.Done, ForkElementCaster.Choose(w, pc, Cls, "Rain", "water"));
        Assert.Equal(ForkElementCaster.AlreadyChosen, ForkElementCaster.Choose(w, pc, Cls, "Eye", "air"));

        Assert.Equal("fire", ForkElementCaster.Forbidden(w, pc, Cls));
        Assert.True(ForkElementCaster.Barred(w, pc, Cls, 34));                     // fire is the opposed element of water
        Assert.False(ForkElementCaster.Barred(w, pc, Cls, 32));
        Assert.False(ForkElementCaster.Barred(w, pc, Cls, 999));                   // no element: free
        Assert.Equal(10, ForkElementCaster.SectSpell(w, pc, Cls, 0));
        Assert.Equal(11, ForkElementCaster.SectSpell(w, pc, Cls, 1));
        Assert.Equal(-1, ForkElementCaster.SectSpell(w, pc, Cls, 2));

        Assert.Equal(2, ForkElementCaster.Required(w, Cls, 1, 0));
        Assert.Equal(2, ForkElementCaster.Shortfall(w, pc, Cls, 1, 0, new[] { 10, 32 }));            // the sect's spell does not count
        Assert.Equal(1, ForkElementCaster.Shortfall(w, pc, Cls, 1, 0, new[] { 10, 30, 32 }));
        Assert.Equal(0, ForkElementCaster.Shortfall(w, pc, Cls, 1, 0, new[] { 10, 30, 31, 32 }));
        Assert.Equal(1, ForkElementCaster.Shortfall(w, pc, Cls, 1, 1, new[] { 11 }));                 // 11 is the sect's, not a pick
    }
}
