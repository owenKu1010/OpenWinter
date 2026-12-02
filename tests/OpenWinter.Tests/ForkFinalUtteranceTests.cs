using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Final Utterance and put-out sigils of the Illumian (fork additions).</summary>
public class ForkFinalUtteranceTests
{
    const int Elf = 1;

    sealed class Recorder : IWorldOutput
    {
        public readonly List<(uint To, string Text)> Messages = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Messages.Add((pc.Id, text));
        public readonly List<(uint Over, string Text, bool ToFaction)> Floats = new();
        public void FloatingText(Creature over, string text, bool toFaction) => Floats.Add((over.Id, text, toFaction));
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
        public int Heard(Creature c) => Messages.Count(m => m.To == c.Id && m.Text.EndsWith("murmurs in Illumian."));
    }

    static (World W, Recorder Out, Area Area) Make(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var lines = Encoding.Latin1.GetString(rm.Read("racialtypes", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = lines.FindIndex(1, l => l.Trim().Length > 0);
        lines[header] = lines[header].TrimEnd() + " ForkUtterance";
        for (int i = header + 1; i < lines.Count; i++)
            if (lines[i].Trim().Length > 0) lines[i] = lines[i].TrimEnd() + (lines[i].TrimStart().Split(' ', '\t')[0] == Elf.ToString() ? " 1" : " ****");
        var src = new MemorySource("utterance");
        src.Set(ResKey.Of("racialtypes", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
        rm.AddFirst(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var rec = new Recorder();
        w.Output = rec;
        var area = new Area { ResRef = "utterance", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        return (w, rec, area);
    }

    static Creature Spawn(World w, Area area, string name, int race, float x, int level = 2, bool pc = false)
    {
        var c = new Creature { Name = new OpenWinter.Aurora.Formats.LocString(name), Race = (ushort)race, MaxHitPoints = 20, CurrentHitPoints = 20 };
        if (pc) c.Player = new PlayerSession { Connection = OpenWinter.Net.LoopbackConnection.CreatePair().Item1, PlayerName = name };
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassFighter, Level = level });
        w.AddToArea(c, area, new Vector3(x, 10, 0), 0, exact: true);
        return c;
    }

    static void Step(World w, float seconds) { for (float t = 0; t < seconds; t += .25f) w.Step(.25f); }

    [DataFact]
    public void TheVoiceIsHeardOneRoundForEachHitDieEvenWithoutTheBody()
    {
        var (w, rec, area) = Make(false);
        var dead = Spawn(w, area, "Aesh", Elf, 10);
        var near = Spawn(w, area, "Near", 6, 15, pc: true);
        var far = Spawn(w, area, "Far", 6, 60, pc: true);
        HitPoints.Die(w, dead, near.Id);
        Step(w, 1);
        Assert.Equal(1, rec.Heard(near));
        Assert.Contains(rec.Messages, m => m.Text == "The voice of Aesh murmurs in Illumian.");
        w.Destroy(dead);
        Step(w, 20);
        Assert.Equal(2, rec.Heard(near));
        Assert.Equal(0, rec.Heard(far));
    }

    [DataFact]
    public void RaisingTheCreatureEndsItAndOthersHaveNone()
    {
        var (w, rec, area) = Make(false);
        var dead = Spawn(w, area, "Aesh", Elf, 10, level: 5);
        var human = Spawn(w, area, "Human", 6, 11);
        var near = Spawn(w, area, "Near", 6, 15, pc: true);
        HitPoints.Die(w, human, near.Id);
        Step(w, 7);
        Assert.Equal(0, rec.Heard(near));
        HitPoints.Die(w, dead, near.Id);
        Step(w, 1);
        HitPoints.Resurrect(w, dead);
        Step(w, 20);
        Assert.Equal(1, rec.Heard(near));
    }

    [DataFact]
    public void ADeadPlayerHearsTheirOwnVoiceAndTheWordsShowOverTheBody()
    {
        var (w, rec, area) = Make(false);
        var dead = Spawn(w, area, "Aesh", Elf, 10, level: 3, pc: true);
        HitPoints.Die(w, dead, dead.Id);
        Step(w, 1);
        Assert.Equal(1, rec.Messages.Count(m => m.To == dead.Id && m.Text == "Your voice murmurs on in Illumian."));
        Assert.Equal(0, rec.Heard(dead));
        var shown = Assert.Single(rec.Floats);
        Assert.Equal((dead.Id, true), (shown.Over, shown.ToFaction));
        Assert.Contains(shown.Text, ForkFinalUtterance.Babble.Concat(ForkFinalUtterance.Omens));
        Step(w, 30);
        Assert.Equal(3, rec.Floats.Count);
    }

    [DataFact]
    public void TheWordsAreBabbleOrAnOmenAndTheListenersHearThem()
    {
        Assert.Contains(ForkFinalUtterance.Words(0, 5), ForkFinalUtterance.Omens);
        Assert.Contains(ForkFinalUtterance.Words(1, 5), ForkFinalUtterance.Babble);
        var (w, rec, area) = Make(false);
        var dead = Spawn(w, area, "Aesh", Elf, 10, level: 1);
        var near = Spawn(w, area, "Near", 6, 15, pc: true);
        HitPoints.Die(w, dead, near.Id);
        Step(w, 1);
        Assert.Equal(1, rec.Messages.Count(m => m.To == near.Id && ForkFinalUtterance.Babble.Concat(ForkFinalUtterance.Omens).Contains(m.Text)));
        Assert.Empty(rec.Floats);
    }

    [DataFact]
    public void TheClassicRulesHaveNone()
    {
        var (w, rec, area) = Make(true);
        var dead = Spawn(w, area, "Aesh", Elf, 10);
        var near = Spawn(w, area, "Near", 6, 15, pc: true);
        HitPoints.Die(w, dead, near.Id);
        Step(w, 14);
        Assert.Equal(0, rec.Heard(near));
    }

    [DataFact]
    public void PutOutSigilsGiveNoWordsAndRelitOnesDoAgain()
    {
        var (w, rec, area) = Make(false);
        var c = Spawn(w, area, "Aesh", Elf, 10, pc: true);
        c.Classes[0] = new CreatureClass { Class = NwRules.ClassSorcerer, Level = 12 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 18;
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Vaulaesh;
        c.Locals.Ints[ForkRaceWords.LevelLocal] = 3;
        c.Locals.Ints[ForkRaceWords.RequestLocal] = ForkRaceWords.Vaulaesh;
        Assert.True(ForkRaceWords.Take(w, c, -1));
        Assert.Equal(3, ForkRaceWords.ArmorClass(w, c));
        int left = CreatureRules.SlotsLeft(w, c, 0, 3);
        c.Locals.Ints[ForkRaceWords.OutLocal] = 1;
        Assert.Equal(0, ForkRaceWords.ArmorClass(w, c));
        Assert.False(ForkRaceWords.Has(w, c, ForkRaceWords.Vaulaesh));
        c.Locals.Ints[ForkRaceWords.RequestLocal] = ForkRaceWords.Vaulaesh;
        Assert.True(ForkRaceWords.Take(w, c, -1));
        Assert.Contains(rec.Messages, m => m.Text == "Your sigils are put out.");
        Assert.Equal(left, CreatureRules.SlotsLeft(w, c, 0, 3));
        c.Locals.Ints.Remove(ForkRaceWords.OutLocal);
        Assert.Equal(3, ForkRaceWords.ArmorClass(w, c));
    }
}
