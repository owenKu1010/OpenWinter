using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using OpenWinter.Game.Scripting;
using System.Text.Json;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 687: the cheat console's server side.</summary>
public class ForkRequest687Tests
{
    static JsonElement Json(object o) => JsonSerializer.SerializeToElement(o);

    static string Hak => TestData.Config == null ? "" : Path.Combine(TestData.Config.UserRoot, "hak", "prc8_2das.hak");

    sealed class PrcFactAttribute : FactAttribute
    {
        public PrcFactAttribute()
        {
            if (!File.Exists(Hak)) Skip = "No prc8_2das.hak";
        }
    }

    [DataFact]
    public void TheCheatConsolesCastAsksNoComponents()
    {
        const int mageArmor = 102;
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Conjurer").Item1.Creature!;
        var w = f.Server.World;
        w.EnableScripts();
        var src = new MemorySource("cheat687cast");
        src.Set(ResKey.Of(SpellTable.ComponentTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  Spell Gold XP\n0 " + mageArmor + " 100 0\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        pc.Gold = 0;
        bool Lands(bool free)
        {
            pc.Effects.RemoveAll(e => e.SpellId == mageArmor);
            pc.Actions.Clear();
            pc.Actions.Add(new CastSpellAction { Spell = mageArmor, Target = pc.Id, Cheat = true, Free = free, Instant = true, CasterLevel = 5 });
            for (int i = 0; i < 8 * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
            return pc.Effects.Any(e => e.SpellId == mageArmor);
        }
        Assert.True(Lands(true));
        Assert.Equal(0, pc.Gold);
        if (ForkPreCast.On(w) && ForkPreCast.Pays(w, pc)) Assert.False(Lands(false));   // what the console's own cast is let off
    }

    [DataFact]
    public void WithNoCostNothingIsTakenAndUndoingItPaysAgain()
    {
        const int mageArmor = 102;
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Spender").Item1.Creature!;
        var w = f.Server.World;
        var src = new MemorySource("cheat687nocost");
        src.Set(ResKey.Of(SpellTable.ComponentTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  Spell Gold XP\n0 " + mageArmor + " 100 0\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var feats = w.Resources.TwoDA("feat");
        int daily = Enumerable.Range(0, feats.RowCount).First(r => feats.GetInt(r, "USESPERDAY", -1) == 1 && feats.GetInt(r, "SUCCESSOR", -1) < 0);
        pc.Feats.Add(daily);
        CreatureRules.EnsureInit(w, pc);
        int uses = CreatureRules.RemainingFeatUses(w, pc, daily);
        Assert.True(uses > 0);
        f.Server.Options.SaveGames = true;

        Assert.Equal("", ForkCheat.Change(w, pc, pc, "flag:nocost", "1"));
        Assert.True(ForkCheat.NoCost(pc));
        CreatureRules.AdjustFeatUses(w, pc, daily, -1);
        Assert.Equal(uses, CreatureRules.RemainingFeatUses(w, pc, daily));
        pc.Gold = 500;
        ForkPreCast.Pay(w, pc, mageArmor);
        Assert.Equal(500, pc.Gold);
        pc.Gold = 0;
        Assert.DoesNotContain(ForkPreCast.Missing(w, pc, mageArmor, -1, GameObject.InvalidId), m => m.Contains("gold"));

        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.False(ForkCheat.NoCost(pc));
        CreatureRules.AdjustFeatUses(w, pc, daily, -1);
        Assert.Equal(uses - 1, CreatureRules.RemainingFeatUses(w, pc, daily));
        pc.Gold = 500;
        ForkPreCast.Pay(w, pc, mageArmor);
        if (ForkPreCast.On(w) && ForkPreCast.Pays(w, pc) && ForkSystems.On(w, ForkSystems.Components)) Assert.Equal(400, pc.Gold);
    }

    [DataFact]
    public void WithNoCostPrcsNewSpellbookKeepsItsCasts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Bookman").Item1.Creature!;
        var w = f.Server.World;
        const string slot = "NewSpellbookMem_53_3";
        PrcPsionics.WriteText(w, pc, slot, "4");
        Assert.Equal("3", ForkCheat.CastsLeft(w, pc, slot, "3"));
        pc.Locals.Ints[ForkCheat.NoCostLocal] = 1;
        Assert.Equal("4", ForkCheat.CastsLeft(w, pc, slot, "3"));
        Assert.Equal("6", ForkCheat.CastsLeft(w, pc, slot, "6"));                 // a rest still fills it
        Assert.Equal("3", ForkCheat.CastsLeft(w, pc, "OtherArray_3", "3"));
    }

    [DataFact]
    public void ALanguageIsGivenAndTakenBackThroughTheLogAndEverySystemIsListed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Talker").Item1.Creature!;
        var w = f.Server.World;
        var src = new MemorySource("cheat687");
        src.Set(ResKey.Of("fork_language", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Label Name\n0 Draconic 1\n1 Elven 2\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        f.Server.Options.SaveGames = true;
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "know:language:1:-1", "1"));
        Assert.True(ForkLanguages.HasLearnt(pc, 1));
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.False(ForkLanguages.HasLearnt(pc, 1));
        Assert.Equal("bad-key", ForkCheat.Change(w, pc, pc, "know:language:77:-1", "1"));
        Assert.Equal("bad-value", ForkCheatSystems.Why(w, pc, "nothing", 1, -1, true));

        var codes = Json(ForkCheatSystems.Of(w, pc)).EnumerateArray().Select(s => s.GetProperty("code").GetString()).ToList();
        foreach (var code in new[] { "psionics", "invocation", "maneuver", "incarnum", "vestige", "utterance", "mystery", "runescar", "epic", "metamagic", "turning", "daily", "pets", "grafts", "language" })
            Assert.Contains(code, codes);
        ForkCheatSystems.Restore(w, pc);
    }

    [PrcFact]
    public void KnowledgeKeptOnAClassNeedsTheClassAndSkipsTheCounts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.Resources.AddFirst(new ErfSource(Hak));   // before anyone enters: the maneuver catalogue is kept from the first look
        w.Resources.ClearCaches();
        var pc = f.Join("Adept").Item1.Creature!;
        f.Server.Options.SaveGames = true;
        foreach (var list in new[] { "power", "invocation", "maneuver", "vestige", "utterance", "mystery", "epic" })
            Assert.True(ForkCheatSystems.Catalog(w, list).Count > 0, list + " is empty");

        var invocation = ForkCheatSystems.Catalog(w, "invocation").Where(x => x.Class == PrcKnownLearning.Warlock).MaxBy(x => x.Level);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        Assert.Equal("no-class", ForkCheatSystems.Why(w, pc, "invocation", invocation.Id, -1, true));

        pc.Classes.Add(new CreatureClass { Class = PrcKnownLearning.Warlock, Level = 1 });   // the highest grade at 1st level
        Assert.Equal("", ForkCheat.Change(w, pc, pc, $"know:invocation:{invocation.Id}:-1", "1"));
        Assert.True(ForkCheatSystems.Has(w, pc, "invocation", invocation.Id));
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.False(ForkCheatSystems.Has(w, pc, "invocation", invocation.Id));

        pc.Classes.Add(new CreatureClass { Class = 236, Level = 1 });
        var strike = PrcManeuvers.Catalog(w, 236).Where(m => m.Type != PrcManeuvers.TypeStance && m.Spell >= 0).MaxBy(m => m.Level);
        Assert.True(ForkCheatSystems.Set(w, pc, "maneuver", strike.Spell, -1, true));
        Assert.Contains(strike.Spell, PrcManeuvers.Readied(w, pc, 236));
        Assert.True(ForkCheatSystems.Set(w, pc, "maneuver", strike.Spell, -1, false));
        Assert.DoesNotContain(strike.Spell, PrcManeuvers.Readied(w, pc, 236));
        Assert.False(ForkCheatSystems.Has(w, pc, "maneuver", strike.Spell));

        var epic = ForkCheatSystems.Catalog(w, "epic")[0];
        Assert.True(ForkCheatSystems.Set(w, pc, "epic", epic.Id, -1, true));
        Assert.True(ForkCheatSystems.Has(w, pc, "epic", epic.Id));
        Assert.True(ForkCheatSystems.Set(w, pc, "epic", epic.Id, -1, false));
        Assert.False(ForkCheatSystems.Has(w, pc, "epic", epic.Id));
    }

    [DataFact]
    public void LoweringExperienceTakesTheLevelAndAbilityKeysCanBeTakenBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Tester").Item1.Creature!;
        var w = f.Server.World;
        f.Server.Options.SaveGames = true;
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "xp", CreatureRules.XPForLevel(w, 4).ToString()));
        int could = pc.TotalLevel;
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "ability:0", "30"));
        Assert.Equal(30, pc.Abilities[0]);
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.NotEqual(30, pc.Abilities[0]);
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "xp", "0"));
        Assert.True(pc.TotalLevel <= could);
        Assert.Equal(1, pc.TotalLevel);
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "flag:noprereq", "1"));
        Assert.Empty(ProgressionRules.ClassErrors(w, pc, 27, true));   // a prestige class a first-level character could not take
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.NotEmpty(ProgressionRules.ClassErrors(w, pc, 27, true));
    }

    [DataFact]
    public void TakingBackItemPropertiesKeepsTheTemporaryOneTemporaryWithItsTag()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Smith").Item1.Creature!;
        var w = f.Server.World;
        f.Server.Options.SaveGames = true;
        var item = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().AddItemProperty(item, new ItemProperty { Type = 56, SubType = 0, CostTable = 2, CostTableValue = 1, Tag = "mine" }, k.Temporary, 600);
        int had = item.Properties.Count;
        Assert.Equal("", ForkCheat.Change(w, pc, item, "iprp", ""));
        Assert.Empty(item.Properties);
        var last = ForkCheat.Log(pc)[^1];
        Assert.NotEqual("", last.BeforeText);
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.Equal(had, item.Properties.Count);
        var back = item.Properties.Single(p => p.Tag == "mine");
        Assert.Equal(k.Temporary, back.DurationType);
        Assert.True(back.ExpiresAt > 0);
    }

    [DataFact]
    public void TheListsAreFilteredGroupedAndPaged()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var spells = Json(ForkCheatList.Query(w, "spell", "", "nwn", "", -1, 0)!);
        Assert.True(spells.GetProperty("total").GetInt32() > 100);
        Assert.Equal(ForkCheatList.PageSize, spells.GetProperty("rows").GetArrayLength());
        Assert.Contains(spells.GetProperty("groups").EnumerateArray(), g => g.GetProperty("key").GetString() == "school:V");
        var third = Json(ForkCheatList.Query(w, "spell", "", "", "school:V", 3, 0)!);
        Assert.All(third.GetProperty("rows").EnumerateArray(), r => Assert.Equal("3 环", r.GetProperty("note").GetString()));
        var feats = Json(ForkCheatList.Query(w, "feat", "", "nwn", "", -1, 0)!);
        Assert.True(feats.GetProperty("total").GetInt32() > 100);
        var items = Json(ForkCheatList.Query(w, "item", "nw_wswls001", "", "", -1, 0)!);
        Assert.Equal("nwn", items.GetProperty("rows")[0].GetProperty("source").GetString());
        var creatures = Json(ForkCheatList.Query(w, "creature", "", "", "", -1, 1)!);
        Assert.True(creatures.GetProperty("total").GetInt32() > 100);
        Assert.NotEqual(0, Json(ForkCheatList.Query(w, "area", "", "", "", -1, 0)!).GetProperty("total").GetInt32());
        Assert.Null(ForkCheatList.Query(w, "nothing", "", "", "", -1, 0));
    }
}
