using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 176: a familiar's empathic link, speech with its master and with its kind (ForkFamiliarBond).</summary>
public class ForkFamiliarBondTests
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
        public readonly List<string> Lines = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Lines.Add(text);
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
    }

    static (World W, Output O, Creature Pc, Creature Cat) Make(bool classic = false)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var o = new Output();
        w.Output = o;
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = 6, Faction = FactionTable.PlayerFaction, Name = new LocString("Pc") };
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        var cat = new Creature { RulesInitialised = true, BaseHitPoints = 10, CurrentHitPoints = 10, MaxHitPoints = 10, Race = 8, AppearanceType = 8, Faction = FactionTable.PlayerFaction, Name = new LocString("Cat") };
        cat.Master = pc.Id;
        cat.AssociateType = 3;
        w.AddToArea(cat, area, new(32, 15, 0), 0, exact: true, enterEvent: false);
        pc.Locals.Ints[ForkFamiliarBond.LinkLocal] = 1;
        return (w, o, pc, cat);
    }

    static void Steps(World w, int n) { for (int i = 0; i < n; i++) w.Step(.1f); }

    [DataFact]
    public void TheMasterFeelsItsFamiliarHurtCharmedAndFarOnceEach()
    {
        var (w, o, pc, cat) = Make();
        Steps(w, 12);
        Assert.Empty(o.Lines);                                     // all well
        cat.CurrentHitPoints = 4;
        Steps(w, 12);
        Assert.False(cat.IsDead);
        Assert.Single(o.Lines);
        Assert.Contains("受了重伤", o.Lines[0]);
        Steps(w, 30);
        Assert.Single(o.Lines);                                    // told once while it lasts

        cat.CurrentHitPoints = 10;                                 // healed
        Steps(w, 12);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = OpenWinter.Game.Combat.CombatK.EffectCharmed, SubType = k.Magical }, k.Permanent, cat, 0);
        Assert.Contains(cat.Effects, x => x.Type == OpenWinter.Game.Combat.CombatK.EffectCharmed);
        Steps(w, 12);
        Assert.Equal(2, o.Lines.Count);
        Assert.Contains("魅惑", o.Lines[1]);

        w.System<EffectSystem>().RemoveWhere(cat, x => x.Type == OpenWinter.Game.Combat.CombatK.EffectCharmed);
        cat.Master = pc.Id;
        cat.CurrentHitPoints = 10;
        Steps(w, 12);
        cat.CurrentHitPoints = 3;                                  // hurt again after healing: told again
        Steps(w, 12);
        Assert.Equal(3, o.Lines.Count);

        pc.Locals.Ints.Remove(ForkFamiliarBond.LinkLocal);         // no link: nothing
        cat.CurrentHitPoints = 10;
        Steps(w, 12);
        cat.CurrentHitPoints = 3;
        Steps(w, 12);
        Assert.Equal(3, o.Lines.Count);
    }

    [DataFact]
    public void SpeechWithTheMasterAndWithItsKind()
    {
        var (w, _, pc, cat) = Make();
        Assert.Null(ForkFamiliarBond.MasterOnly(w, cat));
        cat.Locals.Ints[ForkFamiliarBond.MasterLocal] = 1;
        Assert.Same(pc, ForkFamiliarBond.MasterOnly(w, cat));

        var stray = new Creature { Race = 8, AppearanceType = 8 };
        var dog = new Creature { Race = 8, AppearanceType = 176 };
        var man = new Creature { Race = 6 };
        Assert.True(ForkFamiliarBond.CanSpeakWith(pc, cat));       // the bond
        Assert.False(ForkFamiliarBond.CanSpeakWith(cat, stray));
        cat.Locals.Ints[ForkFamiliarBond.KindLocal] = ForkFamiliarBond.AppearanceBase + 8;
        Assert.True(ForkFamiliarBond.CanSpeakWith(cat, stray));
        Assert.True(ForkFamiliarBond.CanSpeakWith(stray, cat));
        Assert.False(ForkFamiliarBond.CanSpeakWith(cat, dog));
        // Listeners of the cat speaking with its master, players and others alike (GameServer, SocietyService).
        Assert.True(ForkFamiliarBond.Understands(pc, cat, pc));
        Assert.True(ForkFamiliarBond.Understands(stray, cat, pc));    // one of its kind
        Assert.False(ForkFamiliarBond.Understands(man, cat, pc));     // hears the noise
        Assert.False(ForkFamiliarBond.Understands(dog, cat, pc));
        man.Locals.Ints[ForkFamiliarBond.KindLocal] = 8;           // speak with animals
        Assert.True(ForkFamiliarBond.Understands(man, cat, pc));
        Assert.True(ForkFamiliarBond.CanSpeakWith(man, dog));
        Assert.False(ForkFamiliarBond.CanSpeakWith(man, pc));

        var (cw, co, _, ccat) = Make(classic: true);
        ccat.Locals.Ints[ForkFamiliarBond.MasterLocal] = 1;
        Assert.Null(ForkFamiliarBond.MasterOnly(cw, ccat));
        ccat.CurrentHitPoints = 2;
        Steps(cw, 12);
        Assert.Empty(co.Lines);
    }
}
