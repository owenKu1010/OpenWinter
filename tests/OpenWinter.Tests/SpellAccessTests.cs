using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A feat that opens another class's spell list to an arcane caster (fork_spellaccess.2da), after the Rainbow Servant's
/// Cleric Spell Access (Complete Divine): learnt and cast from the caster's own slots, as divine spells unless the
/// spell is also on the sorcerer, wizard or bard list.
/// </summary>
public class SpellAccessTests
{
    const int Wizard = 10, Sorcerer = 9, Access = 27086, CureLight = 32, MageArmor = 102;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int cls)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Servant");
        var w = f.Server.World;
        var source = new MemorySource("fork access");
        source.Set(ResKey.Of("fork_spellaccess", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n   Feat    Column\r\n0  {Access}   Cleric\r\n"));
        w.Resources.AddFirst(source);
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 24; pc.Abilities[NwRules.AbilityCha] = 24;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = cls, Level = 17 });
        CreatureRules.EnsureInit(w, pc);
        pc.SpellSlotsLeft.Clear();
        return (f, w, pc);
    }

    [DataFact]
    public void WithoutTheFeatAClericSpellStaysOffTheArcaneList()
    {
        var (f, w, pc) = Setup(Sorcerer); using var _ = f;
        pc.Classes[0].KnownSpells[1].Add(CureLight);
        Assert.Equal(-1, CreatureRules.SpellLevelFor(w, pc, Sorcerer, CureLight));
        Assert.Null(SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Sorcerer, 0, false));
        Assert.DoesNotContain(CureLight, CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1));
    }

    [DataFact]
    public void TheFeatOpensTheClericListToASorcererWithoutAddingSlots()
    {
        var (f, w, pc) = Setup(Sorcerer); using var _ = f;
        int slots = CreatureRules.SlotsLeft(w, pc, 0, 1);
        pc.Feats.Add(Access);
        Assert.Contains(CureLight, CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1));
        Assert.Single(CreatureRules.ClassSpellsFor(w, pc, Sorcerer, 1), s => s == MageArmor);   // its own list, once
        pc.Classes[0].KnownSpells[1].Add(CureLight);
        var slot = SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Sorcerer, 0, false);
        Assert.NotNull(slot);
        Assert.Equal(1, slot!.SpellLevel);
        Assert.Equal(slots, CreatureRules.SlotsLeft(w, pc, 0, 1));
    }

    [DataFact]
    public void AWizardPreparesAClericSpellFromItsBook()
    {
        var (f, w, pc) = Setup(Wizard); using var _ = f;
        pc.Feats.Add(Access);
        pc.Classes[0].KnownSpells[1].Add(CureLight);
        pc.Classes[0].Memorized[1].Add((CureLight, NwRules.MetaNone, true));
        Assert.NotNull(SpellSlots.Find(w, pc, CureLight, NwRules.MetaNone, Wizard, 0, false));
    }

    [DataFact]
    public void OnlyTheArcaneSpellcastersGainTheList()
    {
        var (f, w, pc) = Setup(Sorcerer); using var _ = f;
        pc.Feats.Add(Access);
        const int Fighter = 4, Druid = 3;
        Assert.Equal(-1, CreatureRules.SpellLevelFor(w, pc, Fighter, CureLight));
        Assert.Equal(CreatureRules.SpellLevelForClass(w, Druid, 6), CreatureRules.SpellLevelFor(w, pc, Druid, 6));   // Bless: not a druid spell
    }

    [DataFact]
    public void ScrollsOfTheOpenedListCanBeUsed()
    {
        var (f, w, pc) = Setup(Sorcerer); using var _ = f;
        const int Bless = 6, CastSpell = 15, UseLimitClass = 63, Cleric = 2;
        var iprp = w.Resources.TwoDA("iprp_spells");
        int row = Enumerable.Range(0, iprp.RowCount).First(r => iprp.GetInt(r, "SpellIndex", -1) == Bless);
        var scroll = new Item { BaseItem = 54 };
        scroll.Properties.Add(new ItemProperty { Type = CastSpell, SubType = row });
        scroll.Properties.Add(new ItemProperty { Type = UseLimitClass, SubType = Cleric });
        var skills = w.System<OpenWinter.Game.Skills.SkillSystem>();
        Assert.False(skills.CanUseItem(pc, scroll, out var __));
        pc.Feats.Add(Access);
        Assert.True(skills.CanUseItem(pc, scroll, out var ___));
    }

    [DataFact]
    public void AChanneledClericSpellIsDivineAndItsOwnSpellsStayArcane()
    {
        var (f, w, pc) = Setup(Sorcerer); using var _ = f;
        const int Bless = 6;                                      // on the cleric and paladin lists only
        Assert.False(CreatureRules.ChanneledAsDivine(w, pc, Sorcerer, Bless));
        pc.Feats.Add(Access);
        Assert.True(CreatureRules.ChanneledAsDivine(w, pc, Sorcerer, Bless));
        Assert.False(CreatureRules.ChanneledAsDivine(w, pc, Sorcerer, CureLight));   // also a bard spell: stays arcane
        Assert.False(CreatureRules.ChanneledAsDivine(w, pc, Sorcerer, MageArmor));
    }
}
