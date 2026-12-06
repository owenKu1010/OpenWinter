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

/// <summary>A spell that comes out of another creature or object (Races of the Wild p.109 conduits): what goes through the emitter, from where, and held touch spells.</summary>
public class ForkSpellEmitterTests
{
    const int Bolt = 0, Touch = 1, Self = 2;

    const string Spells = """
        2DA V2.0

            Label Range TargetType Innate HostileSetting
        0   Bolt  S     0x2A       3      1
        1   Touch T     0x2A       3      0
        2   Self  P     0x01       3      0
        """;

    static (World, Creature Caster, Creature Beast, Creature Foe) Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("emitter");
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(Spells.Replace("\r", "")));
        rm.AddFirst(src);
        var w = new World(rm);
        var area = new Area { ResRef = "emit", Tag = "emit", Width = 10, Height = 1 };
        area.Walkmesh.Add(new(0, 0, 0), new(100, 0, 0), new(100, 10, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(100, 10, 0), new(0, 10, 0), 4, true);
        w.Areas.Add(area);
        Creature Put(string tag, float x)
        {
            var c = new Creature { Tag = tag, CurrentHitPoints = 10, MaxHitPoints = 10 };
            w.Register(c);
            w.AddToArea(c, area, new Vector3(x, 5, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        return (w, Put("caster", 1), Put("beast", 30), Put("foe", 36));
    }

    [Fact]
    public void AnEmitterBeyondItsLinkRangeEndsAndAPsicrystalReachesAMile()
    {
        var (w, caster, beast, _) = Make();                       // the beast is 29 m from the caster
        Assert.True(ForkSpellEmitter.Set(w, caster, beast, 1, 0, true, ""));
        Assert.NotNull(ForkSpellEmitter.Get(w, caster));          // no limit on a plain emitter
        beast.Locals.Ints[ForkSpellEmitter.LinkRangeLocal] = 20;
        Assert.Null(ForkSpellEmitter.Get(w, caster));             // ended: far
        Assert.True(ForkSpellEmitter.Set(w, caster, beast, 1, 0, true, ""));
        beast.Locals.Ints[ForkSpellEmitter.LinkRangeLocal] = 40;
        Assert.NotNull(ForkSpellEmitter.Get(w, caster));
        beast.Locals.Ints.Remove(ForkSpellEmitter.LinkRangeLocal);
        beast.Locals.Objects[ForkPsicrystal.Local] = caster.Id;   // its master's psicrystal: a mile
        Assert.Equal(ForkSpellEmitter.Mile, ForkSpellEmitter.LinkRange(w, beast, caster));
        Assert.NotNull(ForkSpellEmitter.Get(w, caster));
    }

    [Fact]
    public void TheSpellIsMeasuredFromTheEmitter()
    {
        var (w, caster, beast, foe) = Make();
        // Short range is far less than the 35 m between the caster and the foe; the beast stands 6 m from it.
        float range = OpenWinter.Game.Spells.SpellTable.Range(w, Bolt);
        Assert.True(range < 30 && range >= 6, $"range {range}");
        Assert.Equal(default, ForkSpellEmitter.Begin(w, caster, Bolt, foe, foe.Position, range));      // no emitter: as ever

        Assert.True(ForkSpellEmitter.Set(w, caster, beast, 2, 0, emitterSenses: true, "conduit"));
        var (emitter, refusal) = ForkSpellEmitter.Begin(w, caster, Bolt, foe, foe.Position, range);
        Assert.Null(refusal);
        Assert.Same(beast, emitter);

        // Out of the emitter's range: refused, and nothing is used.
        foe.Position = new Vector3(90, 5, 0);
        (emitter, refusal) = ForkSpellEmitter.Begin(w, caster, Bolt, foe, foe.Position, range);
        Assert.Null(emitter);
        Assert.NotNull(refusal);
        Assert.Equal(2, ForkSpellEmitter.Get(w, caster)!.Uses);

        // A spell of personal range, or one aimed at the caster, does not go through it.
        Assert.Equal(default, ForkSpellEmitter.Begin(w, caster, Self, caster, caster.Position, 0));
        Assert.Equal(default, ForkSpellEmitter.Begin(w, caster, Bolt, caster, caster.Position, range));
    }

    [Fact]
    public void ItCarriesSoManySpellsAndEndsWithItsObject()
    {
        var (w, caster, beast, _) = Make();
        Assert.False(ForkSpellEmitter.Set(w, caster, caster, 1, 0, true, ""));
        ForkSpellEmitter.Set(w, caster, beast, 2, 0, true, "conduit");
        ForkSpellEmitter.Used(w, caster);
        Assert.Equal(1, ForkSpellEmitter.Get(w, caster)!.Uses);
        ForkSpellEmitter.Used(w, caster);
        Assert.Null(ForkSpellEmitter.Get(w, caster));

        ForkSpellEmitter.Set(w, caster, beast, 1, 0, true, "conduit");
        Assert.False(ForkSpellEmitter.Clear(w, caster, "other"));
        Assert.True(ForkSpellEmitter.Clear(w, caster, "conduit"));

        ForkSpellEmitter.Set(w, caster, beast, 1, 0, true, "conduit");
        w.Destroy(beast);
        Assert.Null(ForkSpellEmitter.Get(w, caster));
    }

    [Fact]
    public void TheChannelEndsWhenTheEmitterDiesOrTheCasterLeavesTheArea()
    {
        var (w, caster, beast, _) = Make();
        ForkSpellEmitter.Set(w, caster, beast, 2, 0, true, "conduit");
        beast.IsDead = true;                                    // the animal companion dies
        Assert.Null(ForkSpellEmitter.Get(w, caster));

        (w, caster, beast, _) = Make();
        ForkSpellEmitter.Set(w, caster, beast, 2, 0, true, "conduit");
        var elsewhere = new Area { ResRef = "away", Tag = "away", Width = 1, Height = 1 };
        elsewhere.Walkmesh.Add(new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), 4, true);
        w.Areas.Add(elsewhere);
        w.AddToArea(caster, elsewhere, new Vector3(5, 2, 0), 0, exact: true, enterEvent: false);   // the caster changes area
        Assert.Null(ForkSpellEmitter.Get(w, caster));
    }

    [Fact]
    public void ATouchSpellIsHeldByTheEmitterUntilItHits()
    {
        var (w, caster, beast, foe) = Make();
        ForkSpellEmitter.Set(w, caster, beast, 1, 0, true, "conduit");
        // No range to keep for a touch spell: the emitter carries it.
        var (emitter, refusal) = ForkSpellEmitter.Begin(w, caster, Touch, foe, foe.Position, 2.25f);
        Assert.Null(refusal);
        Assert.Same(beast, emitter);

        var info = new SpellCastInfo { SpellId = Touch, Target = foe.Id, CasterLevel = 9 };
        ForkSpellEmitter.Hold(w, beast, caster, info, "****", "conduit");
        Assert.Equal(Touch, ForkSpellEmitter.Held(w, beast)!.Info.SpellId);
        ForkSpellEmitter.Hit(w, caster, foe);                  // another's hit delivers nothing
        Assert.NotNull(ForkSpellEmitter.Held(w, beast));
        ForkSpellEmitter.Hit(w, beast, foe);
        Assert.Null(ForkSpellEmitter.Held(w, beast));
        Assert.False(ForkSpellEmitter.Deliver(w, beast, foe));

        ForkSpellEmitter.Hold(w, beast, caster, info, "****", "conduit");
        Assert.True(ForkSpellEmitter.Drop(w, beast));
        Assert.Null(ForkSpellEmitter.Held(w, beast));
    }
}
