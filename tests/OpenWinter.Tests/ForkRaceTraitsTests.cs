using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What a race is by the book, from racialtypes.2da columns of the fork: tabletop rules only.</summary>
public class ForkRaceTraitsTests
{
    const int Race = 101, Kin = 102, Plain = 100, Wizard = 10, Fighter = 4, Rogue = 8, CharmPerson = 16, Cha = 5;

    static World Make(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("race traits");
        void Set(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n " + text));
        string Row(int r) => r switch
        {
            Race => $"{r} R{r} {Wizard} {Fighter} 2 2 1 1 10 1 Dragon 20 ****\r\n",
            Kin => $"{r} R{r} **** **** **** **** **** **** **** **** **** **** 24\r\n",
            _ => $"{r} R{r} {Wizard} **** **** **** **** **** **** **** **** **** ****\r\n",
        };
        Set("racialtypes", "Label Favored ForkPnpFavored2 ForkPnpLowLight ForkPnpColdProt ForkPnpHeatProt ForkPnpNoBreath ForkPnpReach ForkPnpSeeEthereal ForkPnpType ForkPnpClimb ForkRaceKin\r\n"
            + string.Concat(Enumerable.Range(0, Kin + 1).Select(Row)));
        Set("fork_spell_type", $"Spell Type\r\n0 {CharmPerson} Humanoid\r\n");
        Set("fork_race_uses", $"Race Feat PerHD Uses Ability MinScore\r\n0 {Race} 901 **** **** {Cha} 10\r\n");
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    [DataTheory]
    [InlineData(false, 4)]
    [InlineData(true, 1)]
    public void LowLightVisionSeesTwiceOrFourTimesAsFar(bool classic, int better)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        Assert.Equal(1, CreatureRules.LowLightScale(w, c));
        c.Feats.Add(CreatureRules.FeatLowLightVision);
        Assert.Equal(better, CreatureRules.LowLightScale(w, c));
        var plain = new Creature { Race = Plain };
        plain.Feats.Add(CreatureRules.FeatLowLightVision);
        Assert.Equal(classic ? 1 : 2, CreatureRules.LowLightScale(w, plain));
    }

    [DataTheory]
    [InlineData(false, 2, 3)]
    [InlineData(true, 0, 0)]
    public void ARaceIsProtectedFromColdAndHeatByNature(bool classic, int race, int own)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        Assert.Equal(race, CreatureRules.NaturalProtection(w, c, cold: true));
        Assert.Equal(classic ? 0 : 1, CreatureRules.NaturalProtection(w, c, cold: false));
        Assert.Equal(0, CreatureRules.NaturalProtection(w, new Creature { Race = Plain }, cold: true));
        c.Locals.Ints[CreatureRules.ColdProtLocal] = 3;
        Assert.Equal(own, CreatureRules.NaturalProtection(w, c, cold: true));
    }

    [DataFact]
    public void ColdUpToTheNaturalLevelDoesNothing()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Traveller");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.BaseHitPoints = 1000;
        pc.MaxHitPoints = pc.CurrentHitPoints = 1000;
        CreatureRules.SyncHitPoints(w, pc);
        var weather = w.System<ForkWeatherSystem>();
        weather.Dice = _ => 1;
        pc.Area!.Locals.Ints["OW_COLD"] = 2;
        pc.Locals.Ints[CreatureRules.ColdProtLocal] = 2;
        int hp = HitPoints.Current(pc);
        for (int i = 0; i < 10; i++) weather.Pass(pc, 1000);
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        pc.Locals.Ints[CreatureRules.ColdProtLocal] = 1;                // a level short
        for (int i = 0; i < 10; i++) weather.Pass(pc, 1000);
        Assert.True(Nonlethal.Of(pc) > 0 || HitPoints.Current(pc) < hp);
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SomeDontBreathe(bool classic)
    {
        var w = Make(classic);
        Assert.True(CreatureRules.NeedsBreath(w, new Creature { Race = Plain }));
        Assert.False(CreatureRules.NeedsBreath(w, new Creature { Race = 24 }));         // undead, under either rules
        Assert.False(CreatureRules.NeedsBreath(w, new Creature { Race = 10 }));
        Assert.False(CreatureRules.NeedsBreath(w, new Creature { Race = Kin }));        // descends from the undead
        Assert.Equal(classic, CreatureRules.NeedsBreath(w, new Creature { Race = Race }));
        var own = new Creature { Race = Plain };
        own.Locals.Ints[CreatureRules.NoBreathLocal] = 1;
        Assert.Equal(classic, CreatureRules.NeedsBreath(w, own));
    }

    [DataTheory]
    [InlineData(false, 10)]
    [InlineData(true, 5)]
    public void ARaceReachesFurther(bool classic, int feet)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        Assert.Equal(feet, CreatureRules.ReachFeet(w, c));
        Assert.Equal((feet - 5) * CreatureRules.FeetToMeters, CreatureRules.ExtraReach(w, c), 4);
        var plain = new Creature { Race = Plain };
        Assert.Equal(5, CreatureRules.ReachFeet(w, plain));
        Assert.Equal(0f, CreatureRules.ExtraReach(w, plain));
        plain.Locals.Ints[CreatureRules.ReachLocal] = 15;
        Assert.Equal(classic ? 5 : 15, CreatureRules.ReachFeet(w, plain));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARaceSeesTheEthereal(bool classic)
    {
        var w = Make(classic);
        Assert.Equal(!classic, CreatureRules.SeesEthereal(w, new Creature { Race = Race }));
        Assert.False(CreatureRules.SeesEthereal(w, new Creature { Race = Plain }));
        var own = new Creature { Race = Plain };
        own.Locals.Ints[CreatureRules.SeeEtherealLocal] = 1;
        Assert.Equal(!classic, CreatureRules.SeesEthereal(w, own));
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpellForOneTypeHasNoHoldOnAnother(bool classic)
    {
        var w = Make(classic);
        var dragon = new Creature { Race = Race };
        var plain = new Creature { Race = Plain };
        Assert.Equal(classic ? "Humanoid" : "Dragon", CreatureRules.CreatureType(w, dragon));
        Assert.Equal("Humanoid", CreatureRules.CreatureType(w, plain));
        Assert.Equal("Undead", CreatureRules.CreatureType(w, new Creature { Race = 24 }));
        Assert.Equal("Undead", CreatureRules.CreatureType(w, new Creature { Race = Kin }));
        Assert.Equal(!classic, CreatureRules.WrongTypeForSpell(w, dragon, CharmPerson));
        Assert.Equal(!classic, SpellDefense.Immune(w, dragon, null, CharmPerson, 0, 1, feedback: false));
        Assert.False(CreatureRules.WrongTypeForSpell(w, dragon, CharmPerson + 1));      // not a spell for one type
        Assert.False(CreatureRules.WrongTypeForSpell(w, plain, CharmPerson));           // names no type: the script decides
        plain.Locals.Strings[CreatureRules.TypeLocal] = "humanoid";
        Assert.False(CreatureRules.WrongTypeForSpell(w, plain, CharmPerson));
        plain.Locals.Strings[CreatureRules.TypeLocal] = "Fey";
        Assert.Equal(!classic, CreatureRules.WrongTypeForSpell(w, plain, CharmPerson));
        Assert.Equal(classic, CreatureRules.IsHumanoid(w, plain));
    }

    [DataTheory]
    [InlineData(false, 20)]
    [InlineData(true, 0)]
    public void ARaceHasAClimbSpeed(bool classic, int feet)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        Assert.Equal(feet, CreatureRules.ClimbSpeed(w, c));
        Assert.Equal(!classic, CreatureRules.Climbs(w, c));
        Assert.Equal(1f, CreatureRules.ClimbSpeedFactor(w, c));                         // not on a rock face
        var plain = new Creature { Race = Plain };
        Assert.False(CreatureRules.Climbs(w, plain));
        plain.Locals.Ints[CreatureRules.ClimbSpeedLocal] = 30;
        Assert.Equal(!classic, CreatureRules.Climbs(w, plain));
    }

    [DataTheory]
    [InlineData(false, 1.0)]
    [InlineData(true, 0.8)]
    public void ARaceCanHaveASecondFavouredClass(bool classic, double factor)
    {
        var w = Make(classic);
        Assert.Equal(classic ? -1 : Fighter, CreatureRules.SecondFavoredClass(w, Race));
        Assert.Equal(-1, CreatureRules.SecondFavoredClass(w, Plain));
        var c = new Creature { Race = Race };
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 1 });
        c.Classes.Add(new CreatureClass { Class = Rogue, Level = 1 });
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 3 });
        Assert.Equal((decimal)factor, CreatureRules.MulticlassXPFactor(w, c));
        c.Race = Plain;                                                                 // wizard only: rogue 1 is behind fighter 3
        Assert.Equal(0.8m, CreatureRules.MulticlassXPFactor(w, c));
    }

    [DataTheory]
    [InlineData(false, 0)]
    [InlineData(true, 3)]
    public void AFeatCanNeedAnAbilityScore(bool classic, int low)
    {
        var w = Make(classic);
        var c = new Creature { Race = Race };
        c.Abilities[Cha] = 9;
        Assert.Equal(low, ForkRaceGaps.DailyUses(w, c, 901, 3));
        c.Abilities[Cha] = 10;
        Assert.Equal(3, ForkRaceGaps.DailyUses(w, c, 901, 3));
        Assert.Equal(3, ForkRaceGaps.DailyUses(w, c, 900, 3));
    }
}
