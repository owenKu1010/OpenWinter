using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 459 batch 1: the appearance workshop (ForkLook).</summary>
public class ForkLookTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc, Item Armor) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        var armor = w.Items.FromBlueprint("nw_aarcl004")!;
        w.Register(armor);
        Assert.NotNull(w.Inventory.MoveTo(armor, pc));
        if (!w.Inventory.Equip(pc, armor, 1, force: true)) { pc.Equipment[EquipSlot.Chest] = armor; armor.Possessor = pc.Id; }   // force: no armour-donning time in a fixture
        return (f, w, pc, armor);
    }

    [DataFact]
    public void AnArmourTakesNewPartsAndColoursAndKeepsItsIdentityAndSlot()
    {
        var (f, w, pc, armor) = Setup(); using var fx = f;
        uint id = armor.Id;
        var before = ForkLook.Snapshot(w, armor);
        int chest = before.Parts[7];
        var parts = new int[before.Parts.Length]; Array.Fill(parts, -1); parts[7] = chest == 1 ? 2 : 1;
        var colors = new[] { 5, -1, -1, -1, -1, -1 };
        Assert.Equal("", ForkLook.ApplyItem(w, pc, pc, armor, parts, colors, null));
        var after = ForkLook.Snapshot(w, armor);
        Assert.Equal(parts[7], after.Parts[7]);
        Assert.Equal(5, after.Colors[0]);
        Assert.Equal(before.Colors[1], after.Colors[1]);
        Assert.Equal(id, armor.Id);
        Assert.Same(armor, pc.Equipment[EquipSlot.Chest]);
        Assert.Equal(chest, ForkLook.Original(w, armor).Parts[7]);   // the first look is kept for "back to original"
        Assert.Equal("", ForkLook.ApplyItem(w, pc, pc, armor, ForkLook.Original(w, armor).Parts, ForkLook.Original(w, armor).Colors, null));
        Assert.Equal(chest, ForkLook.Snapshot(w, armor).Parts[7]);
    }

    [DataFact]
    public void AnItemTheTargetDoesNotHoldOrAnOffSwitchRefusesTheChange()
    {
        var (f, w, pc, armor) = Setup(); using var fx = f;
        var other = w.Items.FromBlueprint("nw_aarcl004")!; w.Register(other);
        Assert.Equal("not-held", ForkLook.ApplyItem(w, pc, pc, other, [1], null, null));
        w.Module.Locals.Ints[ForkLook.OffLocal] = 1;
        Assert.Equal("disabled", ForkLook.ApplyItem(w, pc, pc, armor, [1], null, null));
        Assert.Equal("disabled", ForkLook.Rename(w, pc, pc, armor, "x", null, false));
        Assert.False(ForkLook.Allowed(w, pc));
    }

    [DataFact]
    public void ABodyChangeAppliesWhatFitsNamesWhatDoesNotAndKeepsTheOriginal()
    {
        var (f, w, pc, _) = Setup(); using var fx = f;
        var before = ForkLook.BodyOf(w, pc);
        var data = System.Text.Json.JsonDocument.Parse("{\"colors\":{\"hair\":9},\"gender\":1,\"scale\":1.25,\"footstep\":3,\"soundset\":2,\"colors2\":1,\"parts\":{\"BodyPart_Neck\":2,\"Nope\":1}}").RootElement;
        string skipped = ForkLook.ApplyBody(w, pc, pc, data);
        Assert.Equal("parts.BodyPart_Neck,parts.Nope", skipped);   // a kobold is not part-based: its parts are named, not applied
        Assert.Equal(9, pc.Colors[1]);
        Assert.Equal(1, (int)pc.Gender);
        Assert.Equal(1.25f, ForkLook.Scale(pc));
        Assert.Equal(3, ForkLook.Footstep(w, pc));
        Assert.Equal(2, pc.SoundSet);
        Assert.Equal(((System.Collections.Generic.Dictionary<string, int>)before["colors"])["hair"],
            ForkLook.OriginalBody(w, pc).GetProperty("colors").GetProperty("hair").GetInt32());
    }

    [DataFact]
    public void ARenameAndDescriptionCanBeRestored()
    {
        var (f, w, pc, armor) = Setup(); using var fx = f;
        string name = armor.Name.Resolve(w.Resources.Talk), desc = armor.Description;
        Assert.Equal("", ForkLook.Rename(w, pc, pc, armor, "Mine", "A new tale", false));
        Assert.Equal("Mine", armor.Name.Resolve(w.Resources.Talk));
        Assert.Equal("A new tale", armor.Description);
        Assert.Equal("", ForkLook.Rename(w, pc, pc, armor, null, null, true));
        Assert.Equal(name, armor.Name.Resolve(w.Resources.Talk));
        Assert.Equal(desc, armor.Description);
    }

    [DataFact]
    public void TheTargetListHoldsThePlayerFirst()
    {
        var (f, w, pc, _) = Setup(); using var fx = f;
        Assert.Same(pc, ForkLook.Targets(w, pc)[0]);
        Assert.Same(pc, ForkLook.Target(w, pc, pc.Id));
        Assert.Null(ForkLook.Target(w, pc, 12345678));
    }
}

/// <summary>Request 459 batch 4: the cheat console (ForkCheat).</summary>
public class ForkCheatTests
{
    [DataFact]
    public void ACheatIsRefusedOutsideSinglePlayerAndRecordedAndUndoneInIt()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        Assert.Equal("disabled", ForkCheat.Change(w, pc, pc, "gold", "999"));
        f.Server.Options.SaveGames = true;
        int gold = pc.Gold;
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "gold", "999"));
        Assert.Equal(999, pc.Gold);
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "feat:5", "1"));
        Assert.Contains(5, pc.Feats);
        Assert.Equal("bad-key", ForkCheat.Change(w, pc, pc, "charges", "3"));
        Assert.Equal("bad-value", ForkCheat.Change(w, pc, pc, "lc", "500"));
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));          // the feat goes first
        Assert.DoesNotContain(5, pc.Feats);
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.Equal(gold, pc.Gold);
        Assert.Equal("none", ForkCheat.Undo(w, pc, 0));
    }

    [DataFact]
    public void AnItemTakesChargesAndFlagsAndAScaleThatResets()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        f.Server.Options.SaveGames = true;
        var it = w.Items.FromBlueprint("nw_aarcl004")!; w.Register(it);
        Assert.Equal("", ForkCheat.Change(w, pc, it, "charges", "7"));
        Assert.Equal(7, it.Charges);
        Assert.Equal("", ForkCheat.Change(w, pc, it, "identify", "0"));
        Assert.False(it.Identified);
        Assert.Equal("", ForkCheat.Change(w, pc, pc, "visual:10", "2.5"));
        Assert.Equal(2.5f, ForkLook.Scale(pc));
        Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.Equal(1f, ForkLook.Scale(pc));
    }
}

/// <summary>Request 440: the shadestell golem's Shadow Blend.</summary>
public class ForkShadowBlendTests
{
    [DataFact]
    public void ShadowBlendNeedsTheLocalAndAnythingButFullDaylight()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        var skills = w.System<OpenWinter.Game.Skills.SkillSystem>();
        Assert.False(skills.ShadowBlend(pc));
        pc.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ShadowBlendLocal] = 1;
        w.Clock.Hour = 12;
        bool noon = skills.ShadowBlend(pc);
        w.Clock.Hour = 0;
        Assert.True(skills.ShadowBlend(pc));          // night, whatever the area
        Assert.Equal(pc.Area is { IsInterior: true } or { IsUnderground: true }, noon);   // by day it holds only indoors or underground
    }
}

public class ForkCheatSwapTests
{
    [DataFact]
    public void SwappingTwoItemsOfAKindExchangesTheirPropertiesAndTheLogCanUndoIt()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        f.Server.Options.SaveGames = true;
        Item Make() { var i = w.Items.FromBlueprint("nw_aarcl004")!; w.Register(i); Assert.NotNull(w.Inventory.MoveTo(i, pc)); return i; }
        var a = Make(); var b = Make();
        a.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = 1, SubType = 0, CostTable = 2, CostTableValue = 3, OnItem = true, DurationType = 2 });
        pc.Gold = 1_000_000;
        var sword = w.Items.FromBlueprint("nw_wswss001")!; w.Register(sword); Assert.NotNull(w.Inventory.MoveTo(sword, pc));
        Assert.Equal("kind", ForkCheat.Swap(w, pc, pc, a, sword, false));
        Assert.Equal("", ForkCheat.Swap(w, pc, pc, a, b, false));
        Assert.Empty(a.Properties);
        Assert.Single(b.Properties);
        Assert.Equal("", ForkCheat.Undo(w, pc, 0)); Assert.Equal("", ForkCheat.Undo(w, pc, 0));
        Assert.Single(a.Properties);
        Assert.Empty(b.Properties);
        pc.Gold = 0;
        Assert.True(pc.Gold >= 0);
    }
}

/// <summary>Request 461 item 4: the words give up a slot of a PRC newspellbook class.</summary>
public class ForkRaceWordsNewBookTests
{
    [DataFact]
    public void ASpontaneousNewSpellbookClassGivesUpACastOfTheLevelAndTheOtherNothing()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        const int Sorcerer = 9;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 5 });
        Assert.Null(ForkRaceWords.NewBook(w, pc, Sorcerer));                     // no PRC array
        string name = "NewSpellbookMem_" + Sorcerer;
        OpenWinter.Game.Rules.PrcPsionics.Write(w, pc, name, 11);               // the array exists (size + 1)
        OpenWinter.Game.Rules.PrcPsionics.WriteText(w, pc, name + "_2", "3");
        Assert.Equal(name, ForkRaceWords.NewBook(w, pc, Sorcerer));
        Assert.Equal(3, ForkRaceWords.FreeSlots(w, pc, 0, 2));
        Assert.True(ForkRaceWords.SpendSlot(w, pc, 2));
        Assert.Equal(2, ForkRaceWords.FreeSlots(w, pc, 0, 2));
        Assert.False(ForkRaceWords.SpendSlot(w, pc, 3));
    }
}

/// <summary>Request 462: asking a player for a line of text or a creature (ForkPrompt).</summary>
public class ForkPromptTests
{
    [DataFact]
    public void ATextAnswerIsKeptTrimmedAndAStaleOrCancelledOneIsNot()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        Assert.True(ForkPrompt.Text(w, pc, "Name?", 5, ""));
        Assert.False(ForkPrompt.Answer(w, pc, 12345, false, "x", 0, false));     // not the id asked
        int id = LastId();
        Assert.False(ForkPrompt.Answer(w, pc, id, true, "", 0, false));          // the other kind of window
        Assert.True(ForkPrompt.Answer(w, pc, id, false, "Abcdefgh", 0, false));
        Assert.Equal("Abcde", pc.Locals.Strings[ForkPrompt.TextLocal]);
        Assert.Equal(1, pc.Locals.Ints[ForkPrompt.OkLocal]);
        Assert.False(ForkPrompt.Answer(w, pc, id, false, "again", 0, false));    // answered once only
        Assert.True(ForkPrompt.Text(w, pc, "Name?", 5, ""));
        Assert.True(ForkPrompt.Answer(w, pc, LastId(), false, "no", 0, true));
        Assert.Equal("", pc.Locals.Strings[ForkPrompt.TextLocal]);
        Assert.Equal(0, pc.Locals.Ints[ForkPrompt.OkLocal]);
    }

    static int LastId() => ForkPrompt.LastId;

    [DataFact]
    public void APickListFollowsTheHitDiceAndTheAnswerGivesTheRow()
    {
        var f = new ModuleTransitionTests.Fixture(); using var fx = f;
        var (session, _) = f.Join("Kobold");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new OpenWinter.Game.Persistence.MemorySource("pick");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_testpick", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Appearance Name MaxHD\r\n0  100 Wolf 2\r\n1  200 Bear 5\r\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        Assert.Equal(1, ForkPrompt.Pick(w, pc, 3, "", "fork_testpick"));
        Assert.True(ForkPrompt.Answer(w, pc, LastId(), true, "", 0, false));
        Assert.Equal(100, pc.Locals.Ints[ForkPrompt.PickedAppearanceLocal]);
        Assert.Equal(2, ForkPrompt.Pick(w, pc, 0, "", "fork_testpick"));
        Assert.True(ForkPrompt.Answer(w, pc, LastId(), true, "", 9, false));    // an index outside the list is a cancel
        Assert.Equal(-1, pc.Locals.Ints[ForkPrompt.PickedAppearanceLocal]);
        Assert.Equal(0, pc.Locals.Ints[ForkPrompt.OkLocal]);
    }
}
