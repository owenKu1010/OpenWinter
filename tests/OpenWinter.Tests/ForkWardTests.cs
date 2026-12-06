using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 122: circles some creatures can't enter of their own will (ForkWards).</summary>
[Collection("ForkWards")]
public class ForkWardTests
{
    static (World W, Creature Mystic) Make()
    {
        var w = new World(Aurora.Resources.ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        return (w, Add(w, area, 45, 6, 10));
    }

    static Creature Add(World w, OpenWinter.Game.Areas.Area area, float x, int race, int hd)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, Race = (ushort)race, Name = new LocString("Someone") };
        c.Classes.Add(new CreatureClass { Class = 0, Level = hd });
        w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void ABarringWardIsACircleTheBarredOnesPathGoesRound()
    {
        var (w, mystic) = Make();
        var zombie = Add(w, mystic.Area!, 50, CombatK.RaceUndead, 4);
        var man = Add(w, mystic.Area!, 51, 6, 4);
        Assert.True(ForkWards.Add(w, mystic, new ForkWards.Ward { Tag = "AURA", Feet = 10, Race = CombatK.RaceUndead, MaxHD = 10 }));
        var circles = ForkWards.Circles(w, zombie);
        Assert.NotNull(circles);
        Assert.Equal(10 * 0.3048f, Assert.Single(circles!).Radius, 3);
        Assert.Null(ForkWards.Circles(w, man));                                   // it bars the dead only
        mystic.Position = new(49.5f, 15, 0);                                      // the zombie stands inside: no wall round it
        Assert.Null(ForkWards.Circles(w, zombie));
    }

    [DataFact]
    public void BarredCreaturesCantStepInAndAreFoundWhenEngulfed()
    {
        var (w, mystic) = Make();
        var zombie = Add(w, mystic.Area!, 50, CombatK.RaceUndead, 4);
        var lich = Add(w, mystic.Area!, 50.5f, CombatK.RaceUndead, 12);
        var man = Add(w, mystic.Area!, 51, 6, 4);
        Assert.True(ForkWards.Add(w, mystic, new ForkWards.Ward { Tag = "AURA", Feet = 10, Race = CombatK.RaceUndead, MaxHD = 10 }));

        var inside = new System.Numerics.Vector3(46.5f, 15, 0);                  // 1.5 m: within 10 ft
        Assert.Same(mystic, ForkWards.Barring(w, zombie, inside));
        Assert.Null(ForkWards.Barring(w, lich, inside));                         // 12 HD
        Assert.Null(ForkWards.Barring(w, man, inside));                          // not undead
        Assert.Null(ForkWards.Barring(w, zombie, new(49, 15, 0)));               // still outside

        // The mystic walks onto the zombie: found inside once.
        var found = new List<(Creature, string)>();
        void Note(World ww, GameObject o, Creature c, string tag) { if (ww == w) found.Add((c, tag)); }
        ForkWards.Entered += Note;
        try
        {
            ForkWards.Poll(w);
            Assert.Empty(found);
            mystic.Position = new(49, 15, 0);
            ForkWards.Poll(w);
            Assert.Equal(new[] { (zombie, "AURA") }, found);
            ForkWards.Poll(w);
            Assert.Single(found);
            Assert.Null(ForkWards.Barring(w, zombie, new(49.5f, 15, 0)));         // already inside: it may move about
        }
        finally { ForkWards.Entered -= Note; }

        // Classic rules: no blocking.
        mystic.Position = new(45, 15, 0);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Null(ForkWards.Barring(w, zombie, inside));
        Assert.True(ForkWards.Remove(w, mystic, "AURA"));
        Assert.Empty(ForkWards.Tags(mystic));
    }

    [DataFact]
    public void AnAntilifeShellKeepsOutLivingCreaturesOnly()                    // 接口 524
    {
        var (w, cleric) = Make();
        var ward = new ForkWards.Ward { Tag = "SHELL", Feet = 10 };
        ForkWards.Add(w, cleric, ward);
        Assert.True(ForkWards.SetTypes(cleric, "SHELL", ForkWards.Living));
        Assert.False(ForkWards.SetTypes(cleric, "NOPE", "Animal"));
        var shell = ForkWards.Get(cleric, "SHELL")!;                             // the types are kept with the ward, and saved with it
        Assert.Equal(ForkWards.Living, shell.Types);
        var beast = Add(w, cleric.Area!, 50, 20, 6);
        beast.Race = 24;                                                         // an undead
        Assert.Equal("Undead", CreatureRules.CreatureType(w, beast));
        Assert.False(shell.Bars(w, cleric, beast));                              // the dead are not alive
        beast.Race = 8;
        Assert.Equal("Animal", CreatureRules.CreatureType(w, beast));
        Assert.True(shell.Bars(w, cleric, beast));
        Assert.True(ForkWards.SetTypes(cleric, "SHELL", "Fey;Plant"));
        Assert.False(ForkWards.Get(cleric, "SHELL")!.Bars(w, cleric, beast));    // an animal isn't of those
        Assert.True(ForkWards.SetTypes(cleric, "SHELL", ""));
        Assert.True(ForkWards.Get(cleric, "SHELL")!.Bars(w, cleric, beast));     // no types: everyone
    }

    [DataFact]
    public void AMagicCircleKeepsOutNongoodSummonedCreatures()
    {
        var (w, cleric) = Make();
        var ward = new ForkWards.Ward { Tag = "CIRCLE", Feet = 10, Align = ForkWards.NotGood, SummonedOnly = true };
        ForkWards.Add(w, cleric, ward);
        var demon = Add(w, cleric.Area!, 50, 20, 6);
        demon.GoodEvil = 0;
        Assert.False(ward.Bars(w, cleric, demon));                                  // not summoned
        demon.AssociateType = AssociateService.Summoned;
        Assert.True(ward.Bars(w, cleric, demon));
        demon.Master = cleric.Id;
        Assert.False(ward.Bars(w, cleric, demon));                                  // the owner's own
        demon.Master = GameObject.InvalidId;
        demon.GoodEvil = 100;
        Assert.False(ward.Bars(w, cleric, demon));
    }
}
