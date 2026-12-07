using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 777 items 4 (SpellDC against a kind of creature) and 7 (Perform in place of Concentration).</summary>
public class ForkOathCastingTests
{
    const int Toughness = 40, Concentration = 1, Perform = 11;

    static (World, Creature) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(c);
        c.Race = 6;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 4, Level = 4 });
        CreatureRules.EnsureInit(w, c);
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.MaxHitPoints = c.CurrentHitPoints = 1;
        CreatureRules.SyncHitPoints(w, c);
        return (w, c);
    }

    [DataFact]
    public void SpellDcCanBeAgainstAKindOfCreature()
    {
        var (w, caster) = Make(); using var _ = w.Resources;
        var target = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(target);
        target.Race = 6;
        string type = CreatureRules.CreatureType(w, target);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, caster, "vow", $"SpellDC|type:{type},nodamage", "untyped", 4, "Session"));
        Assert.Equal(4, ForkBonuses.ToSpellDcAgainst(w, caster, target, 0));
        Assert.Equal(0, ForkBonuses.ToSpellDc(w, caster, 0));                       // only as that creature saves
        var other = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(other);
        var third = target;
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, other, "vow", "SpellDC|Type:Dragon", "untyped", 4, "Session"));
        Assert.Equal(0, ForkBonuses.ToSpellDcAgainst(w, other, third, 0));          // another kind of creature
        var s = new MemorySource("fork damage spells");
        s.Set(ResKey.Of(ForkSpellDescriptors.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Spell Descriptor\n0  0     Damage\n"));
        w.Resources.AddFirst(s);
        w.Resources.ClearCaches();
        Assert.Equal(0, ForkBonuses.ToSpellDcAgainst(w, caster, target, 0));        // it deals damage now
    }

    [DataFact]
    public void MelodicCastingRollsTheBetterOfPerformAndConcentration()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var lines = Encoding.Latin1.GetString(w.Resources.Read("feat", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        bool header = false;
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0 || lines[i].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
            string cell = !header ? ForkMelodicCasting.Column : lines[i].TrimStart().Split([' ', '\t'], 2)[0] == $"{Toughness}" ? "1" : "****";
            header = true;
            lines[i] = lines[i].TrimEnd() + " " + cell;
        }
        var s = new MemorySource("fork melodic");
        s.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
        w.Resources.AddFirst(s);
        w.Resources.ClearCaches();
        if (c.Skills.Length <= Perform) Array.Resize(ref c.Skills, Perform + 1);
        c.Skills[Perform] = 8;

        Assert.Equal(Concentration, ForkMelodicCasting.Skill(w, c));                // without the feat
        c.Feats.Add(Toughness);
        Assert.Equal(Perform, ForkMelodicCasting.Skill(w, c));
        c.Skills[Concentration] = 20;
        Assert.Equal(Concentration, ForkMelodicCasting.Skill(w, c));                // the better one
        c.Skills[Concentration] = 0;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(Concentration, ForkMelodicCasting.Skill(w, c));
    }
}
