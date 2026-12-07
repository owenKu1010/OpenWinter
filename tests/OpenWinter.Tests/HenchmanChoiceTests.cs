using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Players choosing their henchmen's levels (a fork addition).</summary>
public class HenchmanChoiceTests
{
    const int Fighter = 4, Rogue = 8, Any = 255;

    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    sealed class Output : IWorldOutput
    {
        public readonly List<(uint To, string Text)> Messages = new();
        public readonly List<(string Kind, uint Subject, uint To, JsonElement Data)> Notes = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Messages.Add((pc.Id, text));
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Notes.Add((kind, subject?.Id ?? GameObject.InvalidId, player?.Id ?? GameObject.InvalidId, JsonSerializer.SerializeToElement(data)));
    }

    sealed record Setup(World World, Area Area, Output Out, Creature Pc, Creature Hench)
    {
        public JsonElement Ask(string kind, object data, string answer, Creature? from = null)
        {
            Out.Notes.Clear();
            ClientRequests.Handle(World, from ?? Pc, kind, JsonSerializer.Serialize(data));
            return Assert.Single(Out.Notes, n => n.Kind == answer).Data;
        }
        public string Refused(Creature? from = null, Creature? target = null)
        {
            var r = Ask("levelup-data", new { target = (target ?? Hench).Id }, "levelup-result", from);
            Assert.False(r.GetProperty("ok").GetBoolean());
            return r.GetProperty("errors")[0].GetProperty("message").GetString()!;
        }
        public void Manual(bool on) => Ask("henchman-manual", new { target = Hench.Id, on }, "henchman-manual");
        public int LevelUp(int cls = Any) => HenchmanLevels.LevelUp(World, Hench, cls, true, Any);
        public Creature Player(string tag)
        {
            var pc = new Creature { Tag = tag, Faction = FactionTable.PlayerFaction, CurrentHitPoints = 20, MaxHitPoints = 20 };
            pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = tag };
            World.AddToArea(pc, Area, new Vector3(10, 10, 0), 0);
            return pc;
        }
    }

    static Setup Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        w.Factions.Load(rm);
        var output = new Output();
        w.Output = output;
        var area = new Area { ResRef = "hench_test", Tag = "hench_test", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        var s = new Setup(w, area, output, null!, null!);
        var pc = s.Player("pc");
        // A fighter 1 made as characters are, but nobody's.
        var bic = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Fighter)).Bic!;
        var h = w.Creatures.FromTemplate(bic);
        Assert.False(h.IsPC);
        w.AddToArea(h, area, new Vector3(12, 12, 0), 0);
        AssociateService.Add(w, pc, h, AssociateService.Henchman);
        h.Experience = 0;
        return s with { Pc = pc, Hench = h };
    }

    static object Choice(Setup s, int cls) =>
        new { target = s.Hench.Id, choice = PackageBuilder.Complete(s.World, s.Hench, new LevelChoice { Class = cls }).ToJson() };

    [DataFact]
    public void ThePlayerTakesAHenchmansLevelWhenItHasTheExperience()
    {
        var s = Make();
        var data = s.Ask("levelup-data", new { target = s.Hench.Id }, "levelup-data");
        Assert.False(data.GetProperty("canLevelUp").GetBoolean());
        Assert.True(data.GetProperty("henchman").GetBoolean());
        Assert.Equal((s.Hench.Id, s.Pc.Id), s.Out.Notes.Select(n => (n.Subject, n.To)).Single());

        var early = s.Ask("levelup-apply", Choice(s, Rogue), "levelup-result");
        Assert.Equal("xp", early.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Equal(1, s.Hench.TotalLevel);

        s.Hench.Experience = CreatureRules.XPForLevel(s.World, 2);
        int hp = s.Hench.BaseHitPoints, pcLevel = s.Pc.TotalLevel;
        var done = s.Ask("levelup-apply", Choice(s, Rogue), "levelup-result");
        Assert.True(done.GetProperty("ok").GetBoolean(), done.ToString());
        Assert.Equal(2, done.GetProperty("level").GetInt32());
        Assert.Equal(1, CreatureRules.ClassLevel(s.Hench, Rogue));
        Assert.Equal(hp + ProgressionRules.HitDie(s.World, Rogue), s.Hench.BaseHitPoints);
        Assert.Equal(pcLevel, s.Pc.TotalLevel);
        Assert.DoesNotContain(s.Out.Notes, n => n.Kind is "xp-changed" or "character-sheet");
    }

    [DataFact]
    public void TheSummaryShowsTheWholeHitDieTheLevelGives()
    {
        var s = Make();
        s.Hench.Experience = CreatureRules.XPForLevel(s.World, 2);
        var choice = PackageBuilder.Complete(s.World, s.Hench, new LevelChoice { Class = Fighter });
        s.Out.Notes.Clear();
        ClientRequests.Handle(s.World, s.Pc, "levelup-data", JsonSerializer.Serialize(new { target = s.Hench.Id, choice = choice.ToJson(), summary = true }));
        Assert.All(s.Out.Notes, n => Assert.Equal((s.Hench.Id, s.Pc.Id), (n.Subject, n.To)));
        int shown = s.Out.Notes.Single(n => n.Kind == "levelup-summary").Data.GetProperty("hitPoints").GetInt32();
        int before = CreatureRules.MaxHitPoints(s.World, s.Hench);
        s.Ask("levelup-apply", new { target = s.Hench.Id, choice = choice.ToJson() }, "levelup-result");
        Assert.Equal(shown, CreatureRules.MaxHitPoints(s.World, s.Hench) - before);
    }

    [DataFact]
    public void NobodyElsesAndNoOtherKindOfAssociate()
    {
        var s = Make();
        Assert.Contains("isn't your henchman", s.Refused(from: s.Player("other")));
        Assert.Contains("isn't your henchman", s.Refused(target: s.Player("third")));
        foreach (int type in new[] { AssociateService.AnimalCompanion, AssociateService.Familiar, AssociateService.Summoned, AssociateService.Dominated })
        {
            s.Hench.AssociateType = type;
            Assert.Contains("isn't your henchman", s.Refused());
        }
        s.Hench.AssociateType = AssociateService.Henchman;
        AssociateService.Remove(s.World, s.Pc, s.Hench);
        Assert.Contains("isn't your henchman", s.Refused());
        // An unknown object is refused, not taken for the player.
        var r = s.Ask("levelup-apply", new { target = 0x7FFFFFFFu }, "levelup-result");
        Assert.False(r.GetProperty("ok").GetBoolean());
    }

    [DataFact]
    public void NotInCombatNorWhenDeadNorWhereTheModuleForbidsIt()
    {
        var s = Make();
        s.Hench.InCombat = true;
        Assert.Contains("combat", s.Refused());
        s.Hench.InCombat = false;
        s.Pc.InCombat = true;
        Assert.Contains("combat", s.Refused());
        s.Pc.InCombat = false;
        s.Hench.CurrentHitPoints = -20;
        s.Hench.IsDead = true;
        Assert.Contains("dead", s.Refused());
        s.Hench.IsDead = false;
        s.Hench.CurrentHitPoints = 5;
        s.World.Module.Locals.Ints[HenchmanChoice.OffLocal] = 1;
        Assert.Contains("module", s.Refused());
        s.World.Module.Locals.Ints.Remove(HenchmanChoice.OffLocal);
        s.Ask("levelup-data", new { target = s.Hench.Id }, "levelup-data");
    }

    [DataFact]
    public void ModulesLevelHenchmenAsEverUnlessThePlayerChooses()
    {
        var s = Make();
        s.Hench.Experience = CreatureRules.XPForLevel(s.World, 4);
        Assert.Equal(2, s.LevelUp());
        Assert.Equal(2, s.Hench.TotalLevel);

        s.Manual(true);
        Assert.True(HenchmanChoice.IsManual(s.Hench));
        s.Out.Messages.Clear();
        // A module's loop on the answer ends, as if the levels were taken; the experience still limits it.
        Assert.Equal(3, s.LevelUp());
        Assert.Equal(4, s.LevelUp());
        Assert.Equal(0, s.LevelUp());
        Assert.Equal(2, s.Hench.TotalLevel);
        Assert.Contains("can gain a level", Assert.Single(s.Out.Messages, m => m.To == s.Pc.Id).Text);
        // Asked again later, it answers the same.
        s.World.Step(0.1f);
        Assert.Equal(3, s.LevelUp());

        // The player takes one; the module's next answer follows on from it.
        Assert.True(s.Ask("levelup-apply", Choice(s, Rogue), "levelup-result").GetProperty("ok").GetBoolean());
        Assert.Equal(4, s.LevelUp());

        s.Manual(false);
        Assert.Equal(4, s.LevelUp());
        Assert.Equal(4, s.Hench.TotalLevel);
    }

    [DataFact]
    public void OnlyWhoServesAPlayerWaitsForOne()
    {
        var s = Make();
        s.Manual(true);
        s.Hench.Experience = CreatureRules.XPForLevel(s.World, 4);
        AssociateService.Remove(s.World, s.Pc, s.Hench);
        Assert.Equal(2, s.LevelUp());
        Assert.Equal(2, s.Hench.TotalLevel);
        // Back in the party it waits again, and where the module forbids the choice it doesn't.
        AssociateService.Add(s.World, s.Pc, s.Hench, AssociateService.Henchman);
        Assert.Equal(3, s.LevelUp());
        Assert.Equal(2, s.Hench.TotalLevel);
        s.World.Module.Locals.Ints[HenchmanChoice.OffLocal] = 1;
        Assert.Equal(3, s.LevelUp());
        Assert.Equal(3, s.Hench.TotalLevel);
    }

    [DataFact]
    public void OnlyTheHenchmansPlayerSetsIt()
    {
        var s = Make();
        var r = s.Ask("henchman-manual", new { target = s.Hench.Id, on = true }, "henchman-manual", s.Player("other"));
        Assert.False(r.GetProperty("on").GetBoolean());
        Assert.NotEmpty(r.GetProperty("errors").EnumerateArray());
        Assert.False(HenchmanChoice.IsManual(s.Hench));
    }

    [DataFact]
    public void AScriptSwitchDoesNotCloseAClassTheHenchmanHas()
    {
        var s = Make();
        Assert.True(HenchmanChoice.GoesOn(s.Hench, Fighter));
        Assert.False(HenchmanChoice.GoesOn(s.Hench, Rogue));
        Assert.False(HenchmanChoice.GoesOn(s.Pc, Fighter));
        s.Hench.AssociateType = AssociateService.Summoned;
        Assert.False(HenchmanChoice.GoesOn(s.Hench, Fighter));
    }

    [DataFact]
    public void FeatsPrcWouldTakeBackAreFoundBeforeTheLevelIsTaken()
    {
        var s = Make();
        s.Hench.Experience = CreatureRules.XPForLevel(s.World, 2);
        // PRC's 3.5 two-weapon switch: Two-Weapon Fighting wants dexterity 15, which a fighter built with 10 hasn't.
        s.World.Module.Locals.Ints["PRC_35_TWO_WEAPON_FIGHTING"] = 1;
        s.Hench.Abilities[NwRules.AbilityDex] = 10;
        var choice = new LevelChoice { Class = Fighter };
        choice.Feats.Add(41);
        Assert.Equal(new[] { 41 }, PrcRecommend.Conflicts(s.World, s.Hench, choice, 2));
        s.Hench.Abilities[NwRules.AbilityDex] = 16;
        Assert.Empty(PrcRecommend.Conflicts(s.World, s.Hench, choice, 2));
        // Without PRC8 in the game the level-up asks nothing more of a henchman.
        var plan = ProgressionRules.Plan(s.World, s.Hench, choice);
        int errors = plan.Errors.Count;
        HenchmanChoice.PrcFeatErrors(s.World, s.Hench, choice, plan);
        HenchmanChoice.RefreshPrerequisites(s.World, s.Hench);
        Assert.Equal(errors, plan.Errors.Count);
    }
}
