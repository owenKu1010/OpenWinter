using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A spell stored on a creature and let off by the engine when a condition comes true (PHB 3.5 p.213 Contingency).</summary>
public class ForkContingencyTests
{
    const int Ward = 0, Flee = 1, Bolt = 2;

    const string Spells = """
        2DA V2.0

            Label Range TargetType Innate HostileSetting ImpactScript
        0   Ward  P     0x01       4      0              ****
        1   Flee  P     0x01       5      0              ****
        2   Bolt  S     0x2A       3      0              ****
        """;

    static (World, Creature) Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("contingency");
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(Spells.Replace("\r", "")));
        rm.AddFirst(src);
        var w = new World(rm);
        var area = new Area { ResRef = "cont", Tag = "cont", Width = 1, Height = 1 };
        area.Walkmesh.Add(new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(10, 10, 0), new(0, 10, 0), 4, true);
        w.Areas.Add(area);
        var c = new Creature { Tag = "bearer", CurrentHitPoints = 40, MaxHitPoints = 40 };
        w.Register(c);
        w.AddToArea(c, area, new Vector3(5, 5, 0), 0, exact: true, enterEvent: false);
        return (w, c);
    }

    static ForkContingency.Entry Entry(string tag, int spell, int condition, int value = 0) =>
        new() { Tag = tag, Spell = spell, Condition = condition, Value = value, CasterLevel = 11, SaveDC = 19, MetaMagic = 2, Class = 10, SpellLevel = 4 };

    [Fact]
    public void OneSpellPerTagIsKeptInTheCreaturesLocals()
    {
        var (w, c) = Make();
        Assert.True(ForkContingency.Store(w, c, Entry("contingent", Ward, ForkContingency.HitPointsBelow, 50), 0));
        Assert.True(ForkContingency.Store(w, c, Entry("contingent", Flee, ForkContingency.Manual), 0));     // replaces it
        Assert.True(ForkContingency.Store(w, c, Entry("", Ward, ForkContingency.Grappled), 0));
        Assert.Equal(new[] { "contingent", ForkContingency.DefaultTag }, ForkContingency.Tags(c));
        var e = ForkContingency.Get(w, c, "contingent")!;
        Assert.Equal((Flee, 11, 19, 2, 10, 4), (e.Spell, e.CasterLevel, e.SaveDC, e.MetaMagic, e.Class, e.SpellLevel));
        // In the locals: it is saved with the creature.
        Assert.True(c.Locals.Strings.ContainsKey(ForkContingency.LocalPrefix + "contingent"));

        Assert.False(ForkContingency.Store(w, c, Entry("x", -1, ForkContingency.Manual), 0));
        Assert.False(ForkContingency.Store(w, c, Entry("x", Ward, 99), 0));
        Assert.True(ForkContingency.Clear(c, "contingent"));
        Assert.False(ForkContingency.Clear(c, "contingent"));
        Assert.True(ForkContingency.Clear(c, ""));
        Assert.Empty(ForkContingency.Tags(c));
        Assert.False(c.Locals.Strings.ContainsKey(ForkContingency.LocalTags));
    }

    [Fact]
    public void ItGoesOffWhenItsConditionComesTrueAndIsGone()
    {
        var (w, c) = Make();
        ForkContingency.Store(w, c, Entry("hp", Ward, ForkContingency.HitPointsBelow, 50), 0);
        ForkContingency.Poll(w);
        Assert.NotNull(ForkContingency.Get(w, c, "hp"));           // 40 of 40
        c.CurrentHitPoints = 20;
        ForkContingency.Poll(w);
        Assert.Null(ForkContingency.Get(w, c, "hp"));
        Assert.Equal(Ward, c.LastSpell!.SpellId);
        Assert.Equal((11, 19, 2, c.Id), (c.LastSpell.CasterLevel, c.LastSpell.SaveDC, c.LastSpell.MetaMagic, c.LastSpell.Target));

        ForkContingency.Store(w, c, Entry("fight", Flee, ForkContingency.InCombat), 0);
        ForkContingency.Store(w, c, Entry("held", Ward, ForkContingency.Grappled), 0);
        c.InCombat = true;
        ForkContingency.Poll(w);
        Assert.Null(ForkContingency.Get(w, c, "fight"));
        Assert.NotNull(ForkContingency.Get(w, c, "held"));
        Assert.Equal(Flee, c.LastSpell!.SpellId);
        c.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        ForkContingency.Poll(w);
        Assert.Null(ForkContingency.Get(w, c, "held"));
    }

    [Fact]
    public void AttacksAndSpellsSetItOffAsTheyHappen()
    {
        var (w, c) = Make();
        var foe = new Creature { Tag = "foe", CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(foe);
        w.AddToArea(foe, c.Area!, new Vector3(6, 5, 0), 0, exact: true, enterEvent: false);
        ForkContingency.Store(w, c, Entry("struck", Ward, ForkContingency.MeleeAttacked), 0);
        ForkContingency.Store(w, c, Entry("aimed", Flee, ForkContingency.SpellAimed), 0);
        ForkContingency.Attacked(w, c);
        Assert.Null(ForkContingency.Get(w, c, "struck"));
        Assert.NotNull(ForkContingency.Get(w, c, "aimed"));

        // Its own spell does not count; another's does.
        w.System<OpenWinter.Game.Spells.SpellSystem>().RunImpact(c, new SpellCastInfo { SpellId = Bolt, Target = c.Id, CasterLevel = 5 });
        Assert.NotNull(ForkContingency.Get(w, c, "aimed"));
        w.System<OpenWinter.Game.Spells.SpellSystem>().RunImpact(foe, new SpellCastInfo { SpellId = Bolt, Target = c.Id, CasterLevel = 5 });
        Assert.Null(ForkContingency.Get(w, c, "aimed"));
        Assert.Equal(Flee, c.LastSpell!.SpellId);
    }

    [Fact]
    public void AScriptLetsItOffOrItRunsOutOfTime()
    {
        var (w, c) = Make();
        ForkContingency.Store(w, c, Entry("word", Ward, ForkContingency.Manual), 0);
        ForkContingency.Poll(w);
        Assert.NotNull(ForkContingency.Get(w, c, "word"));
        Assert.True(ForkContingency.Fire(w, c, "word"));
        Assert.False(ForkContingency.Fire(w, c, "word"));
        Assert.Equal(Ward, c.LastSpell!.SpellId);

        ForkContingency.Store(w, c, Entry("day", Flee, ForkContingency.Manual), 30);
        Assert.NotNull(ForkContingency.Get(w, c, "day"));
        w.SkipTime(31);
        Assert.Null(ForkContingency.Get(w, c, "day"));
        Assert.Empty(ForkContingency.Tags(c));
    }
}
