using System.Text.RegularExpressions;
using OpenWinter.Aurora.Resources;
using System.Numerics;
using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The cohort window's rules (a fork addition).</summary>
public class ForkCohortTalkTests
{
    [DataFact]
    public void TheDefendSwitchIsTheAssociateAisNumber()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = System.Text.Encoding.Latin1.GetString(rm.Read("x0_i0_assoc", ResType.Nss)!);
        var m = Regex.Match(source, @"NW_ASC_MODE_DEFEND_MASTER\s*=\s*0x([0-9A-Fa-f]+)");
        Assert.True(m.Success);
        Assert.Equal(ForkCohortTalk.DefendMaster, Convert.ToInt32(m.Groups[1].Value, 16));
    }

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
        public readonly List<(string Kind, JsonElement Data)> Notes = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Notes.Add((kind, JsonSerializer.SerializeToElement(data)));
    }

    static (World, Output, Creature Pc, Creature Cohort) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        w.Factions.Load(rm);
        // The campaign database of a test is its own, never the player's.
        w.System<PersistenceSystem>().RootOverride = Directory.CreateTempSubdirectory("ow_cohort_").FullName;
        var output = new Output();
        w.Output = output;
        var area = new Area { ResRef = "cohort_test", Tag = "cohort_test", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        Creature Add(string tag, float x)
        {
            var c = new Creature { Tag = tag, Faction = FactionTable.PlayerFaction, CurrentHitPoints = 20, MaxHitPoints = 20 };
            w.AddToArea(c, area, new Vector3(x, 10, 0), 0);
            return c;
        }
        var pc = Add("pc", 10);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        var cohort = Add(ForkCohortTalk.CohortTag, 12);
        AssociateService.Add(w, pc, cohort, AssociateService.Henchman);
        w.Module.Locals.Ints[ForkSystems.Variable(ForkCohortTalk.System)] = ForkSystems.New;
        return (w, output, pc, cohort);
    }

    [DataFact]
    public void TheWindowTakesTheConversationsPlaceOnlyWhenTheSystemIsOn()
    {
        var (w, output, pc, cohort) = Make();
        Assert.True(ForkCohortTalk.Talk(w, pc, cohort));
        Assert.Single(output.Notes, n => n.Kind == "cohort");
        w.Module.Locals.Ints[ForkSystems.Variable(ForkCohortTalk.System)] = ForkSystems.Prc;
        Assert.False(ForkCohortTalk.Talk(w, pc, cohort));
    }

    [Fact]
    public void TheLeadershipTableIsPrcs()
    {
        int[] scores = [1, 2, 5, 14, 25, 26, 33, 59, 60, 61, 70, 71];
        int[] levels = [0, 1, 3, 10, 17, 18, 21, 34, 35, 36, 40, 0];
        Assert.Equal(levels, scores.Select(ForkCohortRecruit.LevelForScore).ToArray());
    }

    [DataFact]
    public void RecruitingNeedsLeadershipAndAFreePlace()
    {
        var (w, _, pc, cohort) = Make();
        Assert.Equal(0, ForkCohortRecruit.MaxCohorts(w, pc));
        Assert.Equal("You can't lead cohorts.", ForkCohortRecruit.RecruitError(w, pc));
        pc.Feats.Add(4365);   // Leadership
        Assert.Equal(1, ForkCohortRecruit.MaxCohorts(w, pc));
        Assert.Equal("You have as many cohorts as you can lead.", ForkCohortRecruit.RecruitError(w, pc));
        AssociateService.Remove(w, pc, cohort);
        Assert.Equal("", ForkCohortRecruit.RecruitError(w, pc));
        pc.Locals.Ints[ForkCohortRecruit.RecruitedLocal] = 1;
        Assert.Equal("You have already recruited today.", ForkCohortRecruit.RecruitError(w, pc));
    }

    [DataFact]
    public void TheRecruitWindowIsAnswered()
    {
        var (w, output, pc, _) = Make();
        pc.Feats.Add(4365);
        ClientRequests.Handle(w, pc, "cohort-recruit-data", "{}");
        var told = output.Notes.Single(n => n.Kind == "cohort-recruit").Data;
        Assert.Equal(1, told.GetProperty("max").GetInt32());
        Assert.Single(told.GetProperty("cohorts").EnumerateArray());
        Assert.Equal("You have as many cohorts as you can lead.", told.GetProperty("why").GetString());
        Assert.False(told.GetProperty("canCustom").GetBoolean());
    }

    [DataFact]
    public void TheStartingKitsAreTheBaseGames()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var missing = ForkCohortNative.Kit.SelectMany(k => new[] { k.Armor, k.Weapon, k.Shield, k.Ammo })
            .Where(r => r.Length > 0 && !rm.Contains(r, ResType.Uti)).Distinct().ToArray();
        Assert.Empty(missing);
        Assert.Equal([0, 0, 1, 2, 5, 5], new[] { 1, 4, 5, 9, 21, 40 }.Select(ForkCohortNative.Enhancement).ToArray());
    }

    [DataFact]
    public void ARegisteredCharacterComesBackAsACohortAndSharesExperience()
    {
        var (w, _, pc, old) = Make();
        AssociateService.Remove(w, pc, old);
        pc.Race = 6;
        pc.Name = new OpenWinter.Aurora.Formats.LocString("Registered One");
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        // The fighter's armour, shield and weapon proficiencies.
        foreach (int feat in new[] { 2, 3, 4, 32, 45, 46 }) pc.Feats.Add(feat);
        Assert.True(ForkCohortNative.Register(w, pc));
        var stored = Assert.Single(ForkCohortRecruit.StoredCohorts(w));
        Assert.Equal("Registered One", stored.Name);

        var master = new Creature { Tag = "other", CurrentHitPoints = 20, MaxHitPoints = 20, Race = 6 };
        w.AddToArea(master, pc.Area!, pc.Position + new Vector3(3, 0, 0), 0);
        master.Classes.Add(new CreatureClass { Class = 4, Level = 6 });
        master.Experience = ForkCohortNative.Xp(6);
        master.Facing = MathF.PI / 2;                                     // radians: north
        var cohort = ForkCohortNative.Stored(w, master, stored.Id, 1);
        Assert.NotNull(cohort);
        Assert.Equal(ForkCohortTalk.CohortTag, cohort!.Tag);
        Assert.Equal(90f, cohort.FacingDegrees, 1);                       // it comes back facing the way the master looks
        Assert.Equal(master.Id, cohort.Master);
        Assert.Contains(1 << 1, cohort.Equipment.Keys);   // armour
        Assert.Contains(1 << 4, cohort.Equipment.Keys);   // weapon
        // Without PRC8 loaded, the base game's henchman AI.
        Assert.Equal("x0_ch_hen_combat", cohort.Scripts["ScriptEndRound"]);
        Assert.Equal("x0_ch_hen_heart", cohort.Scripts["ScriptHeartbeat"]);

        int before = cohort.Experience;
        master.Experience += 600;
        ForkCohortNative.Share(w, master, cohort);
        Assert.True(cohort.Experience > before);

        ForkCohortNative.Forget(w, stored.Id);
        Assert.Empty(ForkCohortRecruit.StoredCohorts(w));
    }

    [DataFact]
    public void TheMastersUnidentifiedItemsAreListed()
    {
        var (w, output, pc, cohort) = Make();
        var item = new Item { ResRef = "thing", StackSize = 3, Identified = false };
        w.Register(item);
        pc.Inventory.Add(item);
        ForkCohortTalk.Talk(w, pc, cohort);
        var listed = output.Notes.Single(n => n.Kind == "cohort").Data.GetProperty("items").EnumerateArray().Single();
        Assert.Equal("thing", listed.GetProperty("resref").GetString());
        Assert.Equal(3, listed.GetProperty("stack").GetInt32());
        Assert.False(listed.GetProperty("identified").GetBoolean());
    }

    [DataFact]
    public void TacticsAreSetAndPartingSendsItAway()
    {
        var (w, output, pc, cohort) = Make();
        void Ask(string kind, object data) { output.Notes.Clear(); ClientRequests.Handle(w, pc, kind, JsonSerializer.Serialize(data)); }
        Ask("cohort-tactics", new { target = cohort.Id, stealth = 2, defend = true });
        var told = output.Notes.Single(n => n.Kind == "cohort").Data;
        Assert.Equal(2, told.GetProperty("stealth").GetInt32());
        Assert.True(told.GetProperty("defend").GetBoolean());
        Ask("cohort-dismiss", new { target = cohort.Id });
        Assert.Contains(output.Notes, n => n.Kind == "cohort-gone");
        Assert.NotEqual(pc.Id, cohort.Master);
    }
}
