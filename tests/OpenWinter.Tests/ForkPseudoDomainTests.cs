using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 552: a spontaneous caster's pseudo-domain slots.</summary>
public class ForkPseudoDomainTests
{
    const int Sorcerer = 9;

    [DataFact]
    public void ASorcererCastsADomainSpellFromItsOwnSlotOnceADayAtEachLevel()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Domainer");
        var w = f.Server.World;
        var pc = session.Creature!;
        int domain = -1, spell = -1;
        for (int d = 0; d < w.Resources.TwoDA("domains").RowCount && spell < 0; d++)
            if (ForkDomainSpells.Spell(w, d, 1) is >= 0 and var s) { domain = d; spell = s; }
        Assert.True(spell >= 0);
        var src = new MemorySource("psdom552");
        src.Set(ResKey.Of(ForkPseudoDomain.Table, ResType.TwoDA), Encoding.UTF8.GetBytes($"2DA V2.0\n\n   Class Slots Domains\n0 {Sorcerer} 1 {domain}\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 5 });
        pc.Abilities[5] = 18;
        CreatureRules.EnsureInit(w, pc);

        Assert.Equal(1, ForkPseudoDomain.DomainLevel(w, pc, Sorcerer, spell));
        Assert.Equal(1, ForkPseudoDomain.Left(w, pc, Sorcerer, 1));
        var slot = SpellSlots.Find(w, pc, spell, NwRules.MetaNone, Sorcerer, 0, false);
        Assert.NotNull(slot);
        Assert.True(slot!.PseudoDomain);
        int ordinaryBefore = CreatureRules.SlotsLeft(w, pc, 0, 1);
        SpellSlots.Spend(w, pc, slot);
        Assert.Equal(0, ForkPseudoDomain.Left(w, pc, Sorcerer, 1));
        Assert.Equal(ordinaryBefore, CreatureRules.SlotsLeft(w, pc, 0, 1));     // the ordinary slots are untouched
        Assert.Null(SpellSlots.Find(w, pc, spell, NwRules.MetaNone, Sorcerer, 0, false));   // not known, no slot left
        CreatureRules.RestoreSpells(w, pc);
        Assert.Equal(1, ForkPseudoDomain.Left(w, pc, Sorcerer, 1));
    }
}
