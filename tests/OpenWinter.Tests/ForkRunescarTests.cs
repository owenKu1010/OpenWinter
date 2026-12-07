using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;
using Error = OpenWinter.Game.Rules.ForkRunescars.Error;

namespace OpenWinter.Tests;

/// <summary>The engine's runescars (Unapproachable East, Scribe Runescar).</summary>
[Collection("Static rule toggles")]
public class ForkRunescarTests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int level, int wisdom = 16, bool on = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Scar");
        var w = f.Server.World; w.EnableScripts();
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Runescars)] = on ? ForkSystems.New : ForkSystems.Prc;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ForkRunescars.Class, Level = level });
        CreatureRules.EnsureInit(w, pc);
        pc.Feats.Add(ForkRunescars.ScribeFeat);
        pc.Abilities[NwRules.AbilityWis] = (byte)wisdom;
        pc.MaxHitPoints = pc.CurrentHitPoints = 200;
        w.Inventory.AddGold(pc, 5000);
        CreatureRules.SetXP(w, pc, CreatureRules.XPForLevel(w, level) + 500);
        return (f, w, pc);
    }

    [Fact]
    public void TheTableAndThePricesAreTheBooks()
    {
        int[] Row(int level) => Enumerable.Range(1, 5).Select(t => ForkRunescars.UsesPerDay(level, t)).ToArray();
        Assert.Equal([1, 0, 0, 0, 0], Row(1));
        Assert.Equal([3, 2, 1, 0, 0], Row(5));
        Assert.Equal([4, 4, 3, 3, 2], Row(10));
        Assert.Equal(5, ForkRunescars.MinCasterLevel(3));
        Assert.Equal(5 * 3 * 7, ForkRunescars.GoldCost(3, 7));
        Assert.Equal(4, ForkRunescars.XpCost(3, 7));
        Assert.Equal(32, ForkRunescars.SpellList.Sum(t => t.Length));
    }

    [DataFact]
    public void TheBooksSpellsJoinTheListOnceTheDataHasThem()
    {
        var (f, w, pc) = Setup(7); using var _ = f;
        Assert.Equal(3, ForkRunescars.TierOf(w, 545));
        Assert.Equal(0, ForkRunescars.TierOf(w, 0));
        var spells = w.Resources.TwoDA("spells");
        Assert.Equal(-1, spells.Find("Label", "ZH_AirWalk"));
        Assert.Equal(6, ForkRunescars.ListOf(w, 3).Count());
        Assert.Equal("Label", spells.Columns[0]);
        int row = spells.RowCount;
        // A copy of an existing row after the last one, under the label the data will give the book's spell.
        var lines = Encoding.Latin1.GetString(TwoDA.Fill(spells, row, row, 545)).TrimEnd().Split('\n');
        var cells = lines[^1].Split(' ', 3);
        lines[^1] = $"{cells[0]} ZH_AirWalk {cells[2]}";
        var source = new MemorySource("runescar");
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join('\n', lines) + "\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(7, ForkRunescars.ListOf(w, 3).Count());
        Assert.Equal(3, ForkRunescars.TierOf(w, row));
        Assert.Equal(Error.None, ForkRunescars.Check(w, pc, 1, row, 5));
    }

    [DataFact]
    public void ScribingPaysMarksThePlaceAndHurtsAndARestGivesTheDayBack()
    {
        var (f, w, pc) = Setup(1); using var _ = f;
        int gold = pc.Gold, xp = pc.Experience, hp = pc.CurrentHitPoints;
        Assert.Equal(Error.None, ForkRunescars.Scribe(w, pc, 1, 34, 1));
        Assert.Equal((34, 1), ForkRunescars.Scar(pc, 1));
        Assert.Equal(gold - 5, pc.Gold);
        Assert.Equal(xp, pc.Experience);                       // 5 gp / 25 rounds down to none
        Assert.InRange(hp - pc.CurrentHitPoints, 1, 6);
        Assert.Equal(0, ForkRunescars.UsesLeft(pc, 1));
        Assert.Equal(Error.NoUses, ForkRunescars.Scribe(w, pc, 2, 34, 1));
        CreatureRules.Rest(w, pc);
        Assert.Equal(1, ForkRunescars.UsesLeft(pc, 1));
        Assert.Equal((34, 1), ForkRunescars.Scar(pc, 1));      // the scar stays
        Assert.Equal(Error.Occupied, ForkRunescars.Scribe(w, pc, 1, 34, 1));
    }

    [DataFact]
    public void WhatCannotBeScribed()
    {
        var (f, w, pc) = Setup(5, wisdom: 12); using var _ = f;
        Assert.Equal(Error.Place, ForkRunescars.Check(w, pc, 8, 34, 1));
        Assert.Equal(Error.Spell, ForkRunescars.Check(w, pc, 1, 0, 1));
        Assert.Equal(Error.Tier, ForkRunescars.Check(w, pc, 1, 152, 5));          // 4th level at class level 5
        Assert.Equal(Error.Wisdom, ForkRunescars.Check(w, pc, 1, 545, 5));        // Wis 12, 3rd level needs 13
        Assert.Equal(Error.CasterLevel, ForkRunescars.Check(w, pc, 1, 9, 2));     // 2nd level starts at 3
        Assert.Equal(Error.CasterLevel, ForkRunescars.Check(w, pc, 1, 9, 6));
        CreatureRules.SetXP(w, pc, CreatureRules.XPForLevel(w, 5));
        Assert.Equal(Error.Experience, ForkRunescars.Check(w, pc, 1, 9, 5));      // 50 gp = 2 XP, none to spare
    }

    [DataFact]
    public void OffUnderPrcsVersion()
    {
        var (f, w, pc) = Setup(1, on: false); using var _ = f;
        Assert.Equal(Error.Off, ForkRunescars.Scribe(w, pc, 1, 34, 1));
        Assert.Empty(OpenWinter.Game.Players.ForkRunescarPanel.Rows(w, pc));
    }

    [DataFact]
    public void ReleasingUsesTheScarUpAndSomeAskForMore()
    {
        var (f, w, pc) = Setup(10); using var _ = f;
        Assert.Equal(Error.Empty, ForkRunescars.Release(w, pc, 1));
        Assert.Equal(Error.None, ForkRunescars.Scribe(w, pc, 1, 34, 1));
        Assert.Equal(Error.None, ForkRunescars.Release(w, pc, 1));
        Assert.Null(ForkRunescars.Scar(pc, 1));

        Assert.Equal(Error.None, ForkRunescars.Scribe(w, pc, 2, 545, 5));         // greater magic weapon, no weapon in hand
        Assert.Equal(Error.Item, ForkRunescars.Release(w, pc, 2));
        Assert.NotNull(ForkRunescars.Scar(pc, 2));
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        Assert.Contains(sword.Id.ToString(), System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Players.ForkRunescarPanel.State(w, pc)));
        Assert.NotNull(ForkRunescars.Scar(pc, 2));

        Assert.Equal(Error.None, ForkRunescars.Scribe(w, pc, 3, 130, 9));         // polymorph self has several forms
        Assert.Equal(Error.SubSpell, ForkRunescars.Release(w, pc, 3));
        Assert.NotNull(ForkRunescars.Scar(pc, 3));
    }

    [DataFact]
    public void ThePresetScribesTheSameScarsAgainAndTheRequestsAnswer()
    {
        var (f, w, pc) = Setup(3); using var _ = f;
        Assert.True(ClientRequests.Handle(w, pc, "runescar-scribe", "{\"place\":1,\"spell\":34,\"casterLevel\":2}"));
        Assert.Equal((34, 2), ForkRunescars.Scar(pc, 1));
        Assert.True(ClientRequests.Handle(w, pc, "runescar-preset", "{\"op\":\"save\"}"));
        Assert.Equal((34, 2), ForkRunescars.Preset(pc, 1));
        Assert.Equal(Error.None, ForkRunescars.Release(w, pc, 1));
        Assert.True(ClientRequests.Handle(w, pc, "runescar-preset", "{\"op\":\"scribe\"}"));
        Assert.Equal((34, 2), ForkRunescars.Scar(pc, 1));
        Assert.True(ClientRequests.Handle(w, pc, "runescar-preset", "{\"op\":\"clear\"}"));
        Assert.Null(ForkRunescars.Preset(pc, 1));
    }
}
