using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A true dragon casts with ForkExtraCasterLevels (innate levels by age): through its racial class (row 18, made a sorcerer-table
/// caster by the module) while it has no sorcerer level, through Sorcerer once it has one. Rows of fork_spelllist (Feat, ToClass ARCANE,
/// Class and MinLevel empty) and fork_spellaccess (Column Cleric) follow whichever class it casts with.
/// </summary>
public class ForkDragonSpellListTests
{
    const int Race = 6, Sorcerer = 9, Hidden = 27999, CureLight = 32, MageArmor = 102, Bless = 6, Dragon = ForkDragons.DragonClass;

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int sorcererLevels)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Drake");
        var w = f.Server.World;
        var pc = session.Creature!;
        Table(w, "fork_dragon", "   Race HD Age Str Dex Con Int Wis Cha Natural DR SR Caster Dice Faces BreathDC FearDC\n0  " + Race + " 20 5 0 0 0 0 0 0 5 0 0 10 0 0 0 0\n");
        // the module's part: the racial class takes the sorcerer's casting columns
        var classes = w.Resources.TwoDA("classes");
        var cells = new List<(int, string, string)>();
        foreach (var col in new[] { "SpellCaster", "SpellGainTable", "SpellKnownTable", "SpellTableColumn", "SpellcastingAbil", "MemorizesSpells", "Arcane" })
            if (classes.Get(Sorcerer, col) is { Length: > 0 } v) cells.Add((Dragon, col, v));
        ForkSpellListTests.ClassCells(w, cells.ToArray());
        pc.Race = Race;
        pc.Abilities[NwRules.AbilityCha] = 24; pc.Abilities[NwRules.AbilityInt] = 24;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Dragon, Level = 20 });
        if (sorcererLevels > 0) pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = sorcererLevels });
        CreatureRules.EnsureInit(w, pc);
        pc.SpellSlotsLeft.Clear();
        return (f, w, pc);
    }

    [DataFact]
    public void ThePureDragonCastsThroughItsRacialClass()
    {
        var (f, w, pc) = Setup(0); using var _ = f;
        Assert.Equal(Dragon, ForkExtraCasterLevels.DragonClass(w, pc));
        Assert.Equal(10, CreatureRules.CasterLevel(w, pc, Dragon));
    }

    [DataFact]
    public void AFeatRowOfTheSpellListReachesAPureDragonOnItsRacialClass()
    {
        var (f, w, pc) = Setup(0); using var _ = f;
        Table(w, "fork_spelllist", $"   Feat Class MinLevel Spell SpellLevel ToClass\n0  {Hidden} **** **** {CureLight} 1 ARCANE\n");
        Assert.Equal(-1, ForkSpellLists.ListLevel(w, pc, Dragon, CureLight));
        pc.Feats.Add(Hidden);
        Assert.Equal(1, ForkSpellLists.ListLevel(w, pc, Dragon, CureLight));
        Assert.Equal(1, CreatureRules.SpellLevelFor(w, pc, Dragon, CureLight));
        Assert.Contains(CureLight, CreatureRules.ClassSpellsFor(w, pc, Dragon, 1));
        pc.Classes[0].KnownSpells[1].Add(CureLight);
        Assert.NotNull(SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Dragon, 0, false));
    }

    [DataFact]
    public void AFeatRowReachesADragonWithSorcererLevelsOnSorcerer()
    {
        var (f, w, pc) = Setup(1); using var _ = f;
        Table(w, "fork_spelllist", $"   Feat Class MinLevel Spell SpellLevel ToClass\n0  {Hidden} **** **** {CureLight} 1 ARCANE\n");
        pc.Feats.Add(Hidden);
        Assert.Equal(Sorcerer, ForkExtraCasterLevels.DragonClass(w, pc));
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        ForkExtraCasterLevels.MoveToSorcerer(w, pc);
        Assert.Contains(MageArmor, pc.Classes[1].KnownSpells[1]);
        Assert.Equal(1, ForkSpellLists.ListLevel(w, pc, Sorcerer, CureLight));
        Assert.Contains(CureLight, CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1));
        pc.Classes[1].KnownSpells[1].Add(CureLight);
        Assert.NotNull(SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Sorcerer, 0, false));
        Assert.Equal(0, CreatureRules.CasterLevel(w, pc, Dragon));      // the racial class no longer casts
    }

    [DataFact]
    public void AClericAccessRowReachesAPureDragonAndADragonWithSorcererLevels()
    {
        foreach (int sorc in new[] { 0, 1 })
        {
            var (f, w, pc) = Setup(sorc); using var _ = f;
            int cls = sorc > 0 ? Sorcerer : Dragon;
            Table(w, "fork_spellaccess", $"   Feat Column\n0  {Hidden} Cleric\n");
            Assert.Equal(-1, CreatureRules.SpellLevelFor(w, pc, cls, Bless));
            pc.Feats.Add(Hidden);
            int level = CreatureRules.SpellLevelFor(w, pc, cls, Bless);
            Assert.True(level >= 0);
            Assert.Contains(Bless, CreatureRules.ClassSpellsFor(w, pc, cls, level));
            pc.Classes.First(k => k.Class == cls).KnownSpells[level].Add(Bless);
            Assert.NotNull(SpellSlots.Find(w, pc, Bless, NwRules.MetaNone, cls, 0, false));
        }
    }
}
