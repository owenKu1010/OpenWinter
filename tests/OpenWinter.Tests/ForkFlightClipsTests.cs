using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 503: take-off, landing, glide and dive are said to the clients as clips by name, only for appearances with flight clips.</summary>
public class ForkFlightClipsTests
{
    sealed class Spy : IWorldOutput
    {
        public readonly List<(uint Id, string Clip, float Seconds)> Clips = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void PlayAnimationClip(GameObject o, string clip, float speed, float duration) => Clips.Add((o.Id, clip, duration));
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
    }

    sealed class Sky : IDisposable
    {
        readonly ModuleTransitionTests.Fixture _f = new();
        public readonly Creature Pc;
        public readonly Spy Spy = new();
        public World World => _f.Server.World;
        public Sky()
        {
            Pc = _f.Join("Dragon").Item1.Creature!;
            Pc.Locals.Ints[ForkFlight.SpeedLocal] = 40;
            Pc.Locals.Ints[ForkFlight.ManeuverLocal] = ForkFlight.Perfect;
            World.Output = Spy;
            World.System<ForkFlightClips>().Appearances = new HashSet<int> { Pc.AppearanceType };
        }
        public string[] Said() { var said = Spy.Clips.Select(c => c.Clip).ToArray(); Spy.Clips.Clear(); return said; }
        public void Pass(float seconds) { for (int i = 0; i < seconds * 4; i++) World.Step(0.25f); }
        public void Dispose() => _f.Dispose();
    }

    [DataFact]
    public void ATakeOffAndALandingAreEachShownOnceAndNothingIsSaidOtherwise()
    {
        using var s = new Sky();
        s.Pass(1);
        Assert.Empty(s.Said());
        s.Pc.Locals.Ints[ForkFlight.WantLocal] = 1;
        s.Pass(1);
        Assert.Equal(new[] { ForkFlightClips.Takeoff }, s.Said());
        s.Pass(3);
        Assert.Empty(s.Said());                                                   // flying on: no clip, the motion's own do it
        s.Pc.Locals.Ints.Remove(ForkFlight.WantLocal);
        s.Pass(8);
        Assert.Equal(new[] { ForkFlightClips.Land }, s.Said());
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.StateLocal));
    }

    [DataFact]
    public void AGlideAndADiveLoopUntilTheyEndAndAFlightByAScriptsHeightCountsToo()
    {
        using var s = new Sky();
        s.Pass(1);                                                                // seen on the ground first
        s.Pc.Locals.Ints[CreatureRules.FlyLocal] = 40;                            // up by a script's height, not the flight rules
        s.Pass(1);
        Assert.Equal(new[] { ForkFlightClips.Takeoff }, s.Said());
        s.Pc.Locals.Ints.Remove(CreatureRules.FlyLocal);
        s.Pass(1);
        Assert.Equal(new[] { ForkFlightClips.Land }, s.Said());

        // The flight rules: tiring wings that can glide make it glide for the rest of a round.
        s.Pc.Locals.Ints[ForkFlight.TirelessLocal] = 99;
        s.Pc.Locals.Ints[ForkFlight.GlideLocal] = 40;
        s.Pc.Abilities[NwRules.AbilityCon] = 8;
        s.Pc.Locals.Ints[ForkFlight.WantLocal] = 1;
        for (int i = 0; i < 80 && s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.StateLocal) != ForkFlight.Gliding; i++) s.Pass(0.25f);
        Assert.Equal(ForkFlight.Gliding, s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.StateLocal));
        s.Pass(1);
        var said = s.Spy.Clips.Select(c => (c.Clip, c.Seconds)).ToArray();
        Assert.Equal((ForkFlightClips.Takeoff, 0f), said[0]);
        Assert.Equal((ForkFlightClips.Glide, ForkFlightClips.LoopSeconds), said[1]);
        Assert.Equal(2, said.Length);                                              // a loop is said once
        s.Spy.Clips.Clear();

        // A dive comes before the glide and goes back to it.
        var flight = s.World.System<ForkFlight>();
        var diveType = typeof(ForkFlight).GetNestedType("Dive", System.Reflection.BindingFlags.NonPublic)!;
        var dive = Activator.CreateInstance(diveType)!;
        diveType.GetField("Target")!.SetValue(dive, s.Pc.Id);
        diveType.GetField("Until")!.SetValue(dive, s.World.Time + 1.0);
        ((System.Collections.IDictionary)typeof(ForkFlight).GetField("_dives", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(flight)!)[s.Pc.Id] = dive;
        s.Pass(0.5f);
        Assert.Equal(new[] { ForkFlightClips.Dive }, s.Said());
        s.Pass(1);
        Assert.Equal(new[] { ForkFlightClips.Glide }, s.Said());
        for (int i = 0; i < 100 && s.Pc.Locals.Ints.GetValueOrDefault(ForkFlight.StateLocal) != 0; i++) s.Pass(0.25f);
        var rest = s.Said();
        Assert.Equal(ForkFlightClips.Land, rest[^1]);
        Assert.Contains("", rest);                                                // the glide's loop ended on the way down
    }

    [DataFact]
    public void AnAppearanceWithoutFlightClipsIsNotSpokenOfAndACreatureAlreadyUpIsNotShownTakingOff()
    {
        using var s = new Sky();
        s.World.System<ForkFlightClips>().Appearances = new HashSet<int>();
        s.Pc.Locals.Ints[CreatureRules.FlyLocal] = 40;
        s.Pass(2);
        s.Pc.Locals.Ints.Remove(CreatureRules.FlyLocal);
        s.Pass(2);
        Assert.Empty(s.Said());
        s.Pc.Locals.Ints[CreatureRules.FlyLocal] = 40;
        s.World.System<ForkFlightClips>().Appearances = new HashSet<int> { s.Pc.AppearanceType };
        s.Pass(1);
        Assert.Empty(s.Said());                                                   // first seen aloft: no take-off
        s.Pc.Locals.Ints.Remove(CreatureRules.FlyLocal);
        s.Pass(1);
        Assert.Equal(new[] { ForkFlightClips.Land }, s.Said());
    }
}
