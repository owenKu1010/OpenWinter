using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>A cleric's domain slot is fixed to the last slot of its level: domain spells go there, any other spell is refused.</summary>
public class SpellbookDomainSlotTests : IDisposable
{
    readonly ITestOutputHelper _o;
    readonly string _root = Path.Combine(Path.GetTempPath(), "openwinter-domslot-" + Guid.NewGuid().ToString("N"));
    public SpellbookDomainSlotTests(ITestOutputHelper o) => _o = o;
    public void Dispose() { try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { } }

    [DataFact]
    public void TheDomainSlotIsTheLastSlotAndTakesOnlyDomainSpells()
    {
        string module = Path.Combine(_root, "modules", "dom.mod");
        Directory.CreateDirectory(Path.Combine(_root, "modules"));
        var ifo = new GffStruct().SetLocString("Mod_Name", new LocString("t")).SetResRef("Mod_Entry_Area", "start")
            .SetFloat("Mod_Entry_X", 6).SetFloat("Mod_Entry_Y", 6).SetFloat("Mod_Entry_Dir_X", 1)
            .SetList("Mod_Area_list", [new GffStruct().SetResRef("Area_Name", "start")]);
        var are = new GffStruct().SetString("Tileset", "tin01").SetInt("Width", 1).SetInt("Height", 1).SetString("Tag", "start")
            .SetLocString("Name", new LocString("start")).SetList("Tile_List", [new GffStruct().SetInt("Tile_ID", 23)]);
        File.WriteAllBytes(module, Erf.Write([
            new ErfEntry("module", ResType.Ifo, Gff.Write(ifo, "IFO ")),
            new ErfEntry("start", ResType.Are, Gff.Write(are, "ARE ")),
            new ErfEntry("start", ResType.Git, Gff.Write(new GffStruct(), "GIT ")),
        ], "MOD "));
        var paths = TestData.Paths;
        var w = new World(ResMan.ForModule(new GamePaths(paths.GameRoot, _root, paths.Language), module));
        w.LoadModule();
        var c = new Creature { Tag = "cl", Name = new LocString("cl") };
        w.AddToArea(c, w.Areas.First(), new System.Numerics.Vector3(5, 5, 0), 0);
        CreatureRules.EnsureInit(w, c);
        c.Abilities[4] = 18;
        const int cleric = 2;
        int domain = -1;
        for (int d = 0; d < 40 && domain < 0; d++) if (ForkDomainSpells.Spell(w, d, 1) is >= 0) domain = d;
        Assert.True(domain >= 0);
        var cc = new CreatureClass { Class = cleric, Level = 5, Domain1 = domain, Domain2 = domain };
        c.Classes.Add(cc);
        CreatureRules.EnsureInit(w, c);
        if (!w.Pnp(PnpRule.DomainSlot)) { _o.WriteLine("domain slot rule off in this setup"); return; }
        var reserved = SpellbookRequests.ReservedSlots(w, c, 0, 1);
        int slots = CreatureRules.SpellSlots(w, c, cleric, 1);
        _o.WriteLine($"slots={slots} reserved=[{string.Join(",", reserved)}]");
        Assert.Equal([slots - 1], reserved);
        var own = SpellbookRequests.Preparable(w, c, 0, 1).First(s => s != ForkDomainSpells.Spell(w, domain, 1));
        // a plain spell cannot take the domain slot
        Assert.NotNull(SpellbookRequests.Memorize(w, c, cleric, 1, slots - 1, own, 0));
        // a domain spell asked for slot 0 goes to the domain slot
        Assert.Null(SpellbookRequests.Memorize(w, c, cleric, 1, 0, ForkDomainSpells.Spell(w, domain, 1), 0));
        Assert.Equal(ForkDomainSpells.Spell(w, domain, 1), cc.Memorized[1][slots - 1].Spell);
        Assert.Contains((0, 1, slots - 1), c.DomainSlots);
        Assert.True(cc.Memorized[1].Count < 1 || cc.Memorized[1][0].Spell < 0);
    }
}
