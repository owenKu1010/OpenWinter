using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>ForkLuck (request 100, the luckstealer): luck declared before a roll, lucky spell dice, Fate's Proof.</summary>
public class ForkLuckTests
{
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
        public readonly List<string> Notes = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) => Notes.Add(kind);
    }

    static (World W, Creature C) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "luck_area", Tag = "luck_area" };
        w.Register(area);
        w.Areas.Add(area);
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = 10, Level = 10 });
        c.Race = 3;
        c.MaxHitPoints = c.CurrentHitPoints = 30;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        return (w, c);
    }

    static Func<int, int> Rolls(params int[] faces)
    {
        int i = 0;
        return _ => faces[Math.Min(i++, faces.Length - 1)] - 1;
    }

    [DataFact]
    public void LuckDeclaredBeforeTheRollComesOutOfThePool()
    {
        var (w, c) = Make();
        int dc = 1;
        while (CreatureRules.RollSave(w, c, 1, dc + 1, random: Rolls(10)) == CreatureRules.SaveSucceeded) dc++;   // the highest a 10 makes
        c.Locals.Ints[ForkLuck.Pool] = 3;
        c.Locals.Ints[ForkLuck.Spend] = 5;
        c.Locals.Ints[ForkLuck.Kinds] = ForkLuck.Save;
        // Five declared, three in the pool: +3, the pool is empty and the declaration gone.
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, c, 1, dc + 3, random: Rolls(10)));
        Assert.Equal(0, c.Locals.Ints[ForkLuck.Pool]);
        Assert.False(c.Locals.Ints.ContainsKey(ForkLuck.Spend));
        Assert.Equal(ForkLuck.Save, c.Locals.Ints[ForkLuck.Used]);
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 3, random: Rolls(10)));
        // Declared for attacks, a save leaves it alone.
        c.Locals.Ints[ForkLuck.Pool] = 3;
        c.Locals.Ints[ForkLuck.Spend] = 2;
        c.Locals.Ints[ForkLuck.Kinds] = ForkLuck.Attack;
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 2, random: Rolls(10)));
        Assert.Equal(2, c.Locals.Ints[ForkLuck.Spend]);
        // Any kind (0): this save takes it. Classic rules: nothing.
        c.Locals.Ints[ForkLuck.Kinds] = 0;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 2, random: Rolls(10)));
        Assert.Equal(3, c.Locals.Ints[ForkLuck.Pool]);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 0;
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, c, 1, dc + 2, random: Rolls(10)));
        Assert.Equal(1, c.Locals.Ints[ForkLuck.Pool]);
    }

    [DataFact]
    public void FatesProofRollsAFailedSaveAgainAndTakesItsCost()
    {
        var (w, c) = Make();
        c.Locals.Ints[ForkLuck.Fate] = 2;
        c.Locals.Ints[ForkLuck.FateKinds] = ForkLuck.FateSave;
        c.Locals.Ints[ForkLuck.FateCost] = 5;
        c.Locals.Ints[ForkLuck.Pool] = 6;
        // A natural 1, then a 20: the new roll stands.
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, c, 1, 30, random: Rolls(1, 20)));
        Assert.Equal(1, c.Locals.Ints[ForkLuck.Fate]);
        Assert.Equal(1, c.Locals.Ints[ForkLuck.Pool]);
        Assert.Equal(1, c.Locals.Ints[ForkLuck.FateUsed]);
        // Too few points: the pool is emptied and the script is told (2). A worse roll stands too.
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, 30, random: Rolls(2, 1)));
        Assert.Equal(0, c.Locals.Ints[ForkLuck.Fate]);
        Assert.Equal(0, c.Locals.Ints[ForkLuck.Pool]);
        Assert.Equal(2, c.Locals.Ints[ForkLuck.FateUsed]);
        // No uses left: a failure is a failure.
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, 30, random: Rolls(1, 20)));
    }

    [DataFact]
    public void FatesProofAgainstABlowWaitsForALethalOneWhenAskedTo()
    {
        var (w, c) = Make();
        c.Locals.Ints[ForkLuck.Fate] = 3;
        c.Locals.Ints[ForkLuck.FateKinds] = ForkLuck.FateAttack;
        c.Locals.Ints[ForkLuck.FateWhen] = 1;
        Assert.False(ForkLuck.TakeFate(w, c, ForkLuck.FateAttack, 29, null));
        Assert.False(ForkLuck.TakeFate(w, c, ForkLuck.FateSave, 15, null));       // armed for blows only
        Assert.True(ForkLuck.TakeFate(w, c, ForkLuck.FateAttack, 30, null));
        Assert.Equal(2, c.Locals.Ints[ForkLuck.Fate]);
        c.Locals.Ints[ForkLuck.FateWhen] = 0;
        Assert.True(ForkLuck.TakeFate(w, c, ForkLuck.FateAttack, 1, null));
        c.Locals.Ints[ForkLuck.FateWhen] = 2;                                     // only a script decides
        Assert.False(ForkLuck.TakeFate(w, c, ForkLuck.FateAttack, 99, null));
    }

    [DataFact]
    public void LuckyMagicRollsOneDieInFiveAgain()
    {
        var (w, c) = Make();
        Assert.Equal(0, ForkLuck.Rerolls(w, c, 15));
        c.Locals.Ints[ForkLuck.LuckyDice] = 5;
        Assert.Equal(3, ForkLuck.Rerolls(w, c, 15));
        Assert.Equal(1, ForkLuck.Rerolls(w, c, 1));
        // Ten d6: 1 1 6 6 6 6 6 6 6 2, then the two lowest (the 1s) are rolled again: 4 and 5.
        Assert.Equal(6 * 7 + 2 + 4 + 5, ForkLuck.RollSpellDice(w, c, 6, 10, Rolls(1, 1, 6, 6, 6, 6, 6, 6, 6, 2, 4, 5)));
        // The new value stands even when it is worse: a 3 rolled again to a 1.
        Assert.Equal(1, ForkLuck.RollSpellDice(w, c, 6, 1, Rolls(3, 1)));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkLuck.Rerolls(w, c, 15));
    }

    [DataFact]
    public void FatesProofAskedOfAPlayerWaitsForTheAnswerOrTheClock()
    {
        var (w, c) = Make();
        var foe = w.Creatures.FromTemplate(new GffStruct());
        w.Register(foe);
        var output = new Output();
        w.Output = output;
        c.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc", Creature = c };
        c.Locals.Ints[ForkLuck.Fate] = 3;
        c.Locals.Ints[ForkLuck.FateKinds] = ForkLuck.FateAttack;
        Assert.False(ForkLuck.WantsAsk(w, c, ForkLuck.FateAttack));              // when 0: decided at once, not asked
        c.Locals.Ints[ForkLuck.FateWhen] = 3;
        Assert.True(ForkLuck.WantsAsk(w, c, ForkLuck.FateAttack));
        Assert.False(ForkLuck.WantsAsk(w, c, ForkLuck.FateSave));

        var ask = w.System<ForkFateAsk>();
        bool? answer = null;
        ask.Ask(c, foe, 12, a => answer = a);
        Assert.Contains("fate-ask", output.Notes);
        Assert.True(ask.IsOpen(c));
        bool? second = null;
        ask.Ask(c, foe, 12, a => second = a);                                    // one at a time
        Assert.False(second);
        Assert.Null(answer);
        ask.Respond(c, true);
        Assert.True(answer);
        Assert.False(ask.IsOpen(c));
        ask.Respond(c, false);                                                   // nothing open: ignored
        Assert.True(answer);

        answer = null;
        ask.Ask(c, foe, 12, a => answer = a);
        w.Step(ForkLuck.FateAskSeconds + 1f);                                    // no answer: not used
        Assert.False(answer);
        Assert.False(ask.IsOpen(c));

        Assert.True(ForkLuck.SpendFate(w, c, ForkLuck.FateAttack));
        Assert.Equal(2, c.Locals.Ints[ForkLuck.Fate]);

        // A save can't wait: it follows the standing answer (default use).
        c.Locals.Ints[ForkLuck.FateKinds] = ForkLuck.FateSave;
        Assert.True(ForkLuck.TakeFate(w, c, ForkLuck.FateSave, 15, null));
        c.Locals.Ints[ForkLuck.FateSaveUse] = 0;
        Assert.False(ForkLuck.TakeFate(w, c, ForkLuck.FateSave, 15, null));
        Assert.Equal(1, c.Locals.Ints[ForkLuck.Fate]);

        // Standing limits (ApiLevel 228): only a save missed by little, and only against a dangerous DC.
        c.Locals.Ints[ForkLuck.FateSaveUse] = 1;
        c.Locals.Ints[ForkLuck.FateSaveMaxMiss] = 4;
        Assert.False(ForkLuck.TakeFate(w, c, ForkLuck.FateSave, 15, null, miss: 5));      // too far off: not worth it
        Assert.Equal(1, c.Locals.Ints[ForkLuck.Fate]);
        c.Locals.Ints[ForkLuck.FateSaveMinDc] = 18;
        Assert.False(ForkLuck.TakeFate(w, c, ForkLuck.FateSave, 15, null, miss: 2));      // a small DC: not worth it
        Assert.True(ForkLuck.TakeFate(w, c, ForkLuck.FateSave, 18, null, miss: 4));
        Assert.Equal(0, c.Locals.Ints[ForkLuck.Fate]);
    }
}
