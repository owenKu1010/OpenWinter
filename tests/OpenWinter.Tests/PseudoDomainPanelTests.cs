using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 552, the client's half: the spellbook's pseudo-domain block and the player's choice of domains.</summary>
public class PseudoDomainPanelTests
{
    const int Sorcerer = 9;

    [DataFact]
    public void TheBookShowsTheDomainSlotsAndSpellsAndTheChoiceIsKeptToThePickCount()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Domainer2");
        var w = f.Server.World;
        var pc = session.Creature!;
        var domains = new List<int>();
        for (int d = 0; d < w.Resources.TwoDA("domains").RowCount && domains.Count < 4; d++)
            if (ForkDomainSpells.Raw(w, d, 1) >= 0 && ForkBooks.DomainOpen(w, d)) domains.Add(d);
        Assert.True(domains.Count >= 4);
        var src = new MemorySource("psdompanel552");
        src.Set(ResKey.Of(ForkPseudoDomain.Table, ResType.TwoDA), Encoding.UTF8.GetBytes($"2DA V2.0\n\n   Class Slots Domains Pick\n0 {Sorcerer} 1 {domains[0]} 2\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 5 });
        pc.Abilities[5] = 18;
        CreatureRules.EnsureInit(w, pc);

        Assert.Equal([domains[1], domains[2]], PseudoDomainPanel.Apply(w, pc, Sorcerer, [domains[0], domains[1], domains[2], domains[3]]));   // its own is no pick, two at most
        Assert.Equal($"{domains[1]};{domains[2]}", pc.Locals.Strings[ForkPseudoDomain.ChosenLocal + Sorcerer]);
        Assert.Contains(domains[1], ForkPseudoDomain.Domains(w, pc, Sorcerer));
        Assert.Empty(PseudoDomainPanel.Apply(w, pc, Sorcerer, [99999]));
        Assert.False(pc.Locals.Strings.ContainsKey(ForkPseudoDomain.ChosenLocal + Sorcerer));
        PseudoDomainPanel.Apply(w, pc, Sorcerer, [domains[3]]);

        var used = new HashSet<int>();
        var json = System.Text.Json.JsonSerializer.SerializeToElement(PseudoDomainPanel.State(w, pc, Sorcerer, used));
        Assert.Equal(2, json.GetProperty("pick").GetInt32());
        Assert.Equal(2, json.GetProperty("domains").GetArrayLength());                      // its own and the picked one
        Assert.Equal(1, json.GetProperty("levels")[0].GetProperty("level").GetInt32());
        Assert.Equal(1, json.GetProperty("levels")[0].GetProperty("left").GetInt32());
        Assert.Contains(ForkDomainSpells.Raw(w, domains[0], 1), used);                      // sent with its name and icon
        Assert.True(json.GetProperty("options").EnumerateArray().Any(o => o.GetProperty("row").GetInt32() == domains[3] && o.GetProperty("chosen").GetBoolean()));
        Assert.Null(PseudoDomainPanel.State(w, pc, 0, new HashSet<int>()));                 // a class with no row of the table
    }
}
