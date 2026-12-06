using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 474: Wand Mastery and Attune Magic Weapon (the feats are found by their feat.2da LABEL).</summary>
public class ForkEberronFeatsTests
{
    const int Fireball = 58;

    /// <summary>The game's feat.2da with the three feats added after its last row, so a test needs no data of the module's.</summary>
    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, int Wand, int Attune) Setup(bool withRows = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Eberron");
        var w = f.Server.World;
        var feats = w.Resources.TwoDA("feat");
        int wand = feats.RowCount, attune = wand + 1;
        if (withRows)
        {
            var sb = new StringBuilder("2DA V2.0\n\n   ").Append(string.Join(' ', feats.Columns)).Append('\n');
            string Cell(string v) => v.Length == 0 ? "****" : v.Contains(' ') || v.Contains('"') ? "\"" + v.Replace("\"", "'") + "\"" : v;
            for (int r = 0; r < feats.RowCount; r++)
            {
                sb.Append(r);
                foreach (var c in feats.Columns) sb.Append(' ').Append(Cell(feats.Get(r, c)));
                sb.Append('\n');
            }
            foreach (var (row, label) in new[] { (wand, ForkEberronFeats.WandMastery), (attune, ForkEberronFeats.AttuneMagicWeapon), (attune + 1, ForkEberronFeats.ExtraRings) })
            {
                sb.Append(row);
                foreach (var c in feats.Columns) sb.Append(' ').Append(c == "LABEL" ? label : "****");
                sb.Append('\n');
            }
            var source = new MemorySource("eberron");
            source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes(sb.ToString()));
            w.Resources.AddFirst(source);
            w.Resources.ClearCaches();
        }
        return (f, session.Creature!, w, wand, attune);
    }

    static Item Wand(World w, Creature pc, int baseItem = 46)
    {
        var iprp = w.Resources.TwoDA("iprp_spells");
        int row = Enumerable.Range(0, iprp.RowCount).First(r => iprp.GetInt(r, "SpellIndex", -1) == Fireball);
        var item = new Item { BaseItem = baseItem, StackSize = 1, ResRef = "t", Tag = "t", Charges = 10 };
        item.Properties.Add(new ItemProperty { Type = 15, SubType = row });
        w.Register(item);
        return item;
    }

    static (int Dc, int Cl) Fire(World w, Creature pc, Item wand)
    {
        pc.LastSpell = null;
        var iprp = w.Resources.TwoDA("iprp_spells");
        int row = wand.Properties[0].SubType;
        w.System<SpellSystem>().CastFromItem(pc, wand, row, null, pc.Location);
        return (pc.LastSpell!.SaveDC, pc.LastSpell.CasterLevel);
    }

    [DataFact]
    public void WandMasteryAddsTwoToTheDcAndTheCasterLevelOfAWandOnly()
    {
        var (fx, pc, w, wandFeat, _) = Setup(); using var _ = fx;
        var wand = Wand(w, pc);
        var (dc, cl) = Fire(w, pc, wand);
        pc.Feats.Add(wandFeat);
        Assert.Equal((dc + 2, cl + 2), Fire(w, pc, wand));
        Assert.Equal((dc + 2, cl + 2), Fire(w, pc, Wand(w, pc, 106)));                  // an enchanted wand too
        Assert.Equal((dc, cl), Fire(w, pc, Wand(w, pc, 45)));                           // not a staff
        pc.Feats.Remove(wandFeat);
        Assert.Equal((dc, cl), Fire(w, pc, wand));
    }

    [DataFact]
    public void TheFeatsDoNothingWhenTheirRowIsNotInTheTable()
    {
        var (fx, pc, w, wandFeat, attuneFeat) = Setup(withRows: false); using var _ = fx;
        Assert.Equal(-1, ForkEberronFeats.FeatOf(w, ForkEberronFeats.WandMastery));
        pc.Feats.Add(wandFeat); pc.Feats.Add(attuneFeat);                                // rows the table doesn't have
        var wand = Wand(w, pc);
        var plain = Fire(w, pc, wand);
        Assert.Equal(plain, Fire(w, pc, wand));
        Assert.Equal(0, ForkEberronFeats.Wand(w, pc, wand));
    }

    static Item Sword(World w, Creature pc, bool magic)
    {
        var s = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        s.Properties.Clear();
        if (magic) s.Properties.Add(new ItemProperty { Type = 6, SubType = 0, CostTable = 2, CostTableValue = 1, OnItem = true });
        return s;
    }

    static AttackContext Blow(World w, Creature pc, Item sword) => new() { World = w, Attacker = pc, Target = pc, Weapon = sword, Dice = new ScriptedDice(1, 10) };

    static void Hold(World w, Creature pc, Item sword) => pc.Equipment[EquipSlot.RightHand] = sword;

    [DataFact]
    public void AMagicWeaponHeldForADayGivesPlusOneToAttackAndDamageAndEachWeaponCountsAlone()
    {
        var (fx, pc, w, _, attuneFeat) = Setup(); using var _ = fx;
        var attune = w.System<ForkAttune>();
        var first = Sword(w, pc, true); var second = Sword(w, pc, true); var plain = Sword(w, pc, false);
        pc.Feats.Add(attuneFeat);
        Hold(w, pc, first);
        attune.Tick();                                                                   // the clock starts counting now
        w.Clock.AddHours(12); attune.Tick();
        Assert.InRange(ForkAttune.Held(first, pc.Id), 719, 721);
        Assert.Equal(0, ForkAttune.Bonus(w, Blow(w, pc, first)));                        // half a day: not yet
        w.Clock.AddHours(12); attune.Tick();
        Assert.Equal(1440, ForkAttune.Held(first, pc.Id));
        Assert.Equal(1, ForkAttune.Bonus(w, Blow(w, pc, first)));
        var rules = w.System<CombatSystem>().Rules;
        Assert.Equal(rules.AttackBonus(Blow(w, pc, first)) - 1, rules.AttackBonus(Blow(w, pc, second)));
        // another weapon starts from nothing; the first keeps what it has
        Hold(w, pc, second);
        w.Clock.AddHours(6); attune.Tick();
        Assert.InRange(ForkAttune.Held(second, pc.Id), 359, 361);
        Assert.Equal(0, ForkAttune.Bonus(w, Blow(w, pc, second)));
        Assert.Equal(1, ForkAttune.Bonus(w, Blow(w, pc, first)));
        // a weapon with no property is not magic: it never counts, nor does it give the bonus
        Hold(w, pc, plain);
        w.Clock.AddHours(30); attune.Tick();
        Assert.Equal(0, ForkAttune.Held(plain, pc.Id));
        Assert.Equal(0, ForkAttune.Bonus(w, Blow(w, pc, plain)));
        // without the feat the study is worthless
        pc.Feats.Remove(attuneFeat);
        Assert.Equal(0, ForkAttune.Bonus(w, Blow(w, pc, first)));
    }

    // ---- Extra Rings (request 474 (2)) ----

    static Item Ring(World w, Creature pc, string tag = "ring")
    {
        var item = new Item { BaseItem = 52, StackSize = 1, ResRef = "t", Tag = tag };
        w.Register(item);
        pc.Inventory.Add(item);
        item.Possessor = pc.Id;
        return item;
    }

    [DataFact]
    public void OnlyOneWithExtraRingsCanWearAThirdAndFourthRingAndOnlyARing()
    {
        var (fx, pc, w, _, attune) = Setup(); using var _ = fx;
        int feat = attune + 1;
        var rings = Enumerable.Range(0, 5).Select(i => Ring(w, pc, "r" + i)).ToList();
        var sword = Sword(w, pc, false);
        Assert.True(w.Inventory.Equip(pc, rings[0], 7)); Assert.True(w.Inventory.Equip(pc, rings[1], 8));
        Assert.False(w.Inventory.Equip(pc, rings[2], 18));                               // no feat: two rings only
        Assert.Equal(0, w.Inventory.SlotMask(pc, rings[2]) & EquipSlot.ExtraRings);
        pc.Feats.Add(feat);
        Assert.Equal(EquipSlot.ExtraRings, w.Inventory.SlotMask(pc, rings[2]) & EquipSlot.ExtraRings);
        Assert.False(w.Inventory.Equip(pc, sword, 18));                                  // a ring only
        Assert.True(w.Inventory.Equip(pc, rings[2], 18)); Assert.True(w.Inventory.Equip(pc, rings[3], 19));
        Assert.Equal(rings[3], pc.Equipment[EquipSlot.RightRing2]);
        Assert.Equal(18, InventorySystem.SlotOf(pc, rings[2]));
        Assert.True((bool)w.Inventory.InventoryView(pc).GetType().GetProperty("extraRings")!.GetValue(w.Inventory.InventoryView(pc))!);
    }

    [DataFact]
    public void ARingGoesToTheLeftThenTheRightThenTheThirdAndFourthFingerWhileTheyAreFree()
    {
        var (fx, pc, w, _, attune) = Setup(); using var _ = fx;
        var rings = Enumerable.Range(0, 5).Select(i => Ring(w, pc, "r" + i)).ToList();
        Assert.Equal(7, w.Inventory.AutoSlot(pc, rings[0]));
        w.Inventory.Equip(pc, rings[0], 7);
        Assert.Equal(7, w.Inventory.AutoSlot(pc, rings[1]));                             // no feat: as ever, it takes the left ring's place
        pc.Feats.Add(attune + 1);
        var order = new List<int>();
        foreach (var r in rings.Skip(1)) { int slot = w.Inventory.AutoSlot(pc, r); order.Add(slot); Assert.True(w.Inventory.Equip(pc, r, slot)); }
        Assert.Equal(new[] { 8, 18, 19, 7 }, order);                                     // the fifth finds all four taken and takes the left again
        Assert.Equal(rings[4], pc.Equipment[EquipSlot.LeftRing]);
        Assert.Contains(rings[0], pc.Inventory);
    }

    [DataFact]
    public void LosingTheFeatTakesTheExtraRingsOffIntoThePackOrOntoTheGroundAndTheyKeepWorkingMeanwhile()
    {
        var (fx, pc, w, _, attune) = Setup(); using var _ = fx;
        int feat = attune + 1;
        var a = Ring(w, pc, "a"); var b = Ring(w, pc, "b"); var keep = Ring(w, pc, "keep");
        pc.Feats.Add(feat);
        w.Inventory.Equip(pc, keep, 7); w.Inventory.Equip(pc, a, 18); w.Inventory.Equip(pc, b, 19);
        var system = w.System<ForkExtraRings>();
        system.Tick();
        Assert.Equal(3, pc.Equipment.Count(kv => kv.Value.BaseItem == 52));              // with the feat nothing changes
        pc.Feats.Remove(feat);
        system.Tick();
        Assert.Equal(keep, pc.Equipment[EquipSlot.LeftRing]);
        Assert.False(pc.Equipment.ContainsKey(EquipSlot.LeftRing2)); Assert.False(pc.Equipment.ContainsKey(EquipSlot.RightRing2));
        Assert.Contains(a, pc.Inventory); Assert.Contains(b, pc.Inventory);
        // with the pack full the ring is dropped at its feet
        pc.Feats.Add(feat);
        w.Inventory.Equip(pc, a, 18);
        for (int n = 0; n < 400 && w.Inventory.FirstFit(pc, b) is not null; n++) { var filler = new Item { BaseItem = 52, StackSize = 1, ResRef = "t", Tag = "f" }; w.Register(filler); w.Inventory.CreateOn(filler, pc); }   // same panel as rings
        Assert.Null(w.Inventory.FirstFit(pc, a));                                          // the pack really is full
        pc.Feats.Remove(feat);
        system.Tick();
        Assert.False(pc.Equipment.ContainsKey(EquipSlot.LeftRing2));
        Assert.DoesNotContain(a, pc.Inventory);
        Assert.Equal(pc.Area, a.Area);                                                    // on the ground in the area
    }

    [DataFact]
    public void ARingInTheThirdSlotSurvivesSavingAndAFileWithoutTheFeatLosesItAndAnOldFileReadsAsBefore()
    {
        var (fx, pc, w, _, attune) = Setup(); using var _ = fx;
        int feat = attune + 1;
        var one = Ring(w, pc, "one"); var two = Ring(w, pc, "two");
        w.Inventory.Equip(pc, one, 7);
        var old = OpenWinter.Game.Persistence.ObjectSerializer.ToBytes(w, pc)!;                          // a character that has never worn more than two
        var oldCopy = (Creature)OpenWinter.Game.Persistence.ObjectSerializer.FromBytes(w, old, pc.Location, null)!;
        Assert.Equal(new[] { EquipSlot.LeftRing }, oldCopy.Equipment.Keys.Where(k => (k & EquipSlot.LeftRing) != 0));
        Assert.False(oldCopy.Equipment.ContainsKey(EquipSlot.LeftRing2));
        pc.Feats.Add(feat);
        w.Inventory.Equip(pc, two, 18);
        var bytes = OpenWinter.Game.Persistence.ObjectSerializer.ToBytes(w, pc)!;
        var back = (Creature)OpenWinter.Game.Persistence.ObjectSerializer.FromBytes(w, bytes, pc.Location, null)!;
        Assert.Equal("two", back.Equipment[EquipSlot.LeftRing2].Tag);                    // the slot is the struct's type: no format change
        back.Feats.Remove(feat);                                                         // the same file read for a character without the feat
        w.System<ForkExtraRings>().Tick();
        Assert.False(back.Equipment.ContainsKey(EquipSlot.LeftRing2));
        Assert.Contains(back.Inventory, i => i.Tag == "two");
    }

    [DataFact]
    public void ARestStudiesAWeaponInThePackForTheHoursOfTheRestAndTheCandidatesAreTheUnstudiedMagicOnesInIt()
    {
        var (fx, pc, w, _, attuneFeat) = Setup(); using var _ = fx;
        pc.Feats.Add(attuneFeat);
        var pack = Sword(w, pc, true); var plain = Sword(w, pc, false); var held = Sword(w, pc, true);
        Hold(w, pc, held); pc.Inventory.Remove(held);
        var candidates = ForkAttune.Candidates(w, pc);
        Assert.Equal(new[] { pack }, candidates);                                           // not the plain one, not the one in her hand (the clock counts that)
        ForkAttune.Add(w, pc, pack, 8 * 60);
        ForkAttune.Add(w, pc, pack, 8 * 60);
        Assert.Equal(960, ForkAttune.Held(pack, pc.Id));
        Assert.NotEmpty(ForkAttune.Candidates(w, pc));                                      // still short of the 24 hours
        ForkAttune.Add(w, pc, pack, 8 * 60);
        Assert.Equal(1440, ForkAttune.Held(pack, pc.Id));
        ForkAttune.Add(w, pc, pack, 600);
        Assert.Equal(1440, ForkAttune.Held(pack, pc.Id));                                   // the 24 hours are the most
        Assert.Empty(ForkAttune.Candidates(w, pc));
    }
}
