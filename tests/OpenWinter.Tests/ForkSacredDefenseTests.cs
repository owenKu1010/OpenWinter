using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 350: the Champion of Torm's Sacred Defense (feat 904) is +1 to every save per 2 class levels.</summary>
public class ForkSacredDefenseTests
{
    [DataFact]
    public void SacredDefenseAddsOnePerTwoTormLevelsToEverySave()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        using var _ = w.Resources;
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(c);
        c.Race = 6;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 32, Level = 5 });
        CreatureRules.EnsureInit(w, c);
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        CreatureRules.SyncHitPoints(w, c);
        int[] Saves() => new[] { NwRules.SaveFort, NwRules.SaveReflex, NwRules.SaveWill }.Select(s => CreatureRules.SavingThrow(w, c, s)).ToArray();
        var before = Saves();
        c.Feats.Add(904);
        var after = Saves();
        for (int i = 0; i < 3; i++) Assert.Equal(before[i] + 2, after[i]);          // 5 levels: +2
        c.Classes[0].Level = 10;
        var with = Saves();
        c.Feats.Remove(904);
        var without = Saves();
        for (int i = 0; i < 3; i++) Assert.Equal(without[i] + 5, with[i]);          // 10 levels: +5
        c.Feats.Add(904);
        c.Classes[0].Level = 1;
        c.Classes.Add(new CreatureClass { Class = 4, Level = 3 });
        var one = Saves();
        c.Feats.Remove(904);
        for (int i = 0; i < 3; i++) Assert.Equal(Saves()[i], one[i]);                // 1 level: nothing yet
    }
}
