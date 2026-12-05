using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 331: spell components by the book (PHB 3.5 p.174) — who pays, costs that grow, a focus to hold, and the
/// spell component pouch (a PnP rule left out unless chosen).
/// </summary>
public class ForkSpellComponentTests
{
    const int MageArmor = 102, Wizard = 10, Cleric = 2;

    [Fact]
    public void ThePouchIsPlayedUnlessLeftOut()
    {
        Assert.False(World.PnpLeftOut(0, 0, PnpRule.ComponentPouch));                          // request 444: on by default
        var (off, off2) = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: true);
        Assert.Equal((0, 1 << (56 - 32)), (off, off2));
        Assert.True(World.PnpLeftOut(off, off2, PnpRule.ComponentPouch));
        Assert.Equal((0, 0), World.PnpWith(off, off2, PnpRule.ComponentPouch, leftOut: false));
        Assert.False(World.PnpLeftOut(0, 0, PnpRule.SpellRange));
        Assert.True(World.PnpLeftOut(-1, -1, PnpRule.SpellRange));
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string table)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Caster");
        var w = f.Server.World; w.EnableScripts();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 24; pc.Abilities[NwRules.AbilityWis] = 24;
        var src = new OpenWinter.Game.Persistence.MemorySource("spellcomp331");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(SpellTable.ComponentTable, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + table));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, pc);
    }

    static void Run(ModuleTransitionTests.Fixture f, float seconds)
    {
        for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++) f.Server.Tick(1f / GameServer.TickRate);
    }

    static bool Lands(ModuleTransitionTests.Fixture f, World w, Creature pc, int cls, out int left)
    {
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = cls, Level = 20 });
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].Memorized[1].Add((MageArmor, 0, true));
        pc.Effects.RemoveAll(e => e.SpellId == MageArmor);
        pc.Actions.Clear();
        pc.Actions.Add(new CastSpellAction { Spell = MageArmor, Target = pc.Id });
        Run(f, 8f);
        left = pc.Classes[0].Memorized.Sum(l => l.Count(m => m.Spell == MageArmor && m.Ready));
        return pc.Effects.Any(e => e.SpellId == MageArmor);
    }

    static Item Carry(World w, Creature c, string tag)
    {
        var item = new Item { BaseItem = 24, StackSize = 1, ResRef = tag.ToLowerInvariant(), Tag = tag };
        w.Register(item);
        c.Inventory.Add(item);
        item.Possessor = c.Id;
        return item;
    }

    [DataFact]
    public void OnlyPlayersAndTheirHenchmenPay()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP\n0 {MageArmor} 100 0\n"); using var fx = f;
        Assert.True(ForkPreCast.Pays(w, pc));
        var npc = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(npc, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        Assert.False(ForkPreCast.Pays(w, npc));                                // a monster or NPC has what its spells need
        npc.Gold = 0;
        Assert.Null(ForkPreCast.Check(w, npc, MageArmor, Wizard, 1, 0, npc.Id));
        ForkPreCast.Pay(w, npc, MageArmor, Wizard);
        Assert.Equal(0, npc.Gold);
        AssociateService.Add(w, pc, npc, AssociateService.Henchman);
        Assert.True(ForkPreCast.Pays(w, npc));                                 // a player's henchman pays
        Assert.Equal("components", ForkPreCast.Check(w, npc, MageArmor, Wizard, 1, 0, npc.Id));
        npc.Locals.Ints[ForkPreCast.PaysLocal] = -1;                           // the creature's own word decides
        Assert.False(ForkPreCast.Pays(w, npc));
        npc.Locals.Ints.Remove(ForkPreCast.PaysLocal);
        AssociateService.Remove(w, pc, npc);
        w.Module.Locals.Ints[ForkPreCast.PayersLocal] = 1;                      // a module where everyone pays
        Assert.True(ForkPreCast.Pays(w, npc));
        w.Module.Locals.Ints.Remove(ForkPreCast.PayersLocal);

        pc.Gold = 0;
        pc.Locals.Ints[ForkPreCast.PaysLocal] = -1;
        Assert.True(Lands(f, w, pc, Wizard, out _));
        Assert.Equal(0, pc.Gold);
    }

    [DataFact]
    public void ACostCanGrowWithHitDiceOrWithUnitsAScriptNames()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Per PerGold PerXP MinXP\n0 {MageArmor} 1000 0 2 1000 0 0\n1 1 0 0 1 100 100 1000\n");
        using var fx = f;
        Assert.Equal((1000, 0), ForkPreCast.Cost(w, MageArmor, Wizard, pc));
        pc.Locals.Ints[ForkPreCast.UnitsLocal] = 3;                            // a hallow with a 3rd-level spell bound
        Assert.Equal((4000, 0), ForkPreCast.Cost(w, MageArmor, Wizard, pc));
        var t = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(t, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        int hd = t.TotalLevel;
        Assert.True(hd > 0);
        Assert.Equal((100 * hd, Math.Max(1000, 100 * hd)), ForkPreCast.Cost(w, 1, Wizard, pc, t.Id));   // a simulacrum
        pc.Gold = 10000;
        Assert.True(Lands(f, w, pc, Wizard, out _));
        Assert.Equal(6000, pc.Gold);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkPreCast.UnitsLocal));      // paid, the units are gone
    }

    [DataFact]
    public void AFocusMustBeHeldAndIsNotSpent()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus\n0 {MageArmor} 0 0 ow_jade_circlet\n"); using var fx = f;
        Assert.False(Lands(f, w, pc, Wizard, out int left)); Assert.Equal(1, left);  // not cast, the slot kept
        var jade = Carry(w, pc, "OW_JADE_CIRCLET");
        Assert.True(Lands(f, w, pc, Wizard, out _));
        Assert.False(jade.IsDestroyed);
    }

    [DataFact]
    public void ThePouchOrAHolySymbolUnlessLeftOut()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP M DF\n0 {MageArmor} 0 0 1 2\n"); using var fx = f;
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: true).Off2;
        Assert.True(Lands(f, w, pc, Wizard, out _));                           // left out: components at hand
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: false).Off2;
        Assert.True(w.Pnp(PnpRule.ComponentPouch));
        pc.Locals.Ints[ForkComponentPouch.GivenLocal] = 3;                     // the ones given were thrown away
        Assert.False(Lands(f, w, pc, Wizard, out int left)); Assert.Equal(1, left);
        Assert.False(ForkPreCast.HasPouch(w, pc, MageArmor, Cleric));          // M/DF: a cleric needs the holy symbol
        Carry(w, pc, ForkPreCast.PouchTag);
        Assert.True(Lands(f, w, pc, Wizard, out _));
        Assert.False(ForkPreCast.HasPouch(w, pc, MageArmor, Cleric));          // the pouch isn't a holy symbol
        Carry(w, pc, ForkPreCast.HolySymbolTag);
        Assert.True(ForkPreCast.HasPouch(w, pc, MageArmor, Cleric));
        var npc = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(npc, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        Assert.Null(ForkPreCast.Check(w, npc, MageArmor, Wizard, 1, 0, npc.Id));   // monsters and NPCs aren't held to it
    }

    [DataFact]
    public void ThePouchAndHolySymbolAreGivenOnceWhileTheRuleIsPlayed()
    {
        var (f, w, pc) = Setup("  Spell Gold XP\n"); using var fx = f;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: true).Off2;
        ForkComponentPouch.Give(w, pc);
        Assert.Null(w.Inventory.FindByTag(pc, ForkPreCast.PouchTag));            // left out: nothing in the backpack
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: false).Off2;
        ForkComponentPouch.Give(w, pc);
        var pouch = w.Inventory.FindByTag(pc, ForkPreCast.PouchTag);
        Assert.NotNull(pouch);
        Assert.Equal("施法材料包", pouch!.Name.FirstString);
        Assert.Null(w.Inventory.FindByTag(pc, ForkPreCast.HolySymbolTag));        // an arcane caster gets no holy symbol
        ForkComponentPouch.Give(w, pc);
        Assert.Single(w.Inventory.AllItems(pc), i => i.Tag == ForkPreCast.PouchTag);
        w.Destroy(pouch);                                                          // thrown away: not given again
        ForkComponentPouch.Give(w, pc);
        Assert.Null(w.Inventory.FindByTag(pc, ForkPreCast.PouchTag));
        pc.Classes.Add(new CreatureClass { Class = Cleric, Level = 1 });           // a divine class later: the symbol then
        ForkComponentPouch.Give(w, pc);
        Assert.NotNull(w.Inventory.FindByTag(pc, ForkPreCast.HolySymbolTag));
        Assert.Equal(3, pc.Locals.Ints[ForkComponentPouch.GivenLocal]);

        var npc = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(npc, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        npc.Classes.Clear(); npc.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        ForkComponentPouch.Give(w, npc);
        Assert.Null(w.Inventory.FindByTag(npc, ForkPreCast.PouchTag));           // an NPC carries its own
        AssociateService.Add(w, pc, npc, AssociateService.Henchman);
        ForkComponentPouch.Give(w, npc);
        Assert.NotNull(w.Inventory.FindByTag(npc, ForkPreCast.PouchTag));        // a henchman gets one too
    }
}
