using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 312, 314, 315, 318, 319: scrying noticed, sensors that can be found and ended, windows during a view,
/// wind on ranged attacks and items tied to a creature.</summary>
public class ForkScryTests
{
    sealed class Connection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static (World W, OpenWinter.Game.Areas.Area Area, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = Person(w, area, "Seer", 30);
        pc.Player = new PlayerSession { Connection = new Connection(), PlayerName = "pc" };
        pc.Player.Creature = pc;
        return (w, area, pc);
    }

    static Creature Person(World w, OpenWinter.Game.Areas.Area area, string name, float x, string tag = "")
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString(name), Tag = tag };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        w.AddToArea(c, area, new Vector3(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void NobodyCanScryIntoSigilFromOutsideButThoseInsideCan()
    {
        var (w, area, pc) = Make();
        var outsider = new Creature { RulesInitialised = true, Name = new LocString("Far") };
        var target = Person(w, area, "Target", 40);
        Assert.False(ForkScry.Notify(w, outsider, target, Location.Invalid, 5, null));       // an ordinary area
        area.Locals.Ints[ForkSigil.SigilLocal] = 1;
        Assert.True(ForkScry.Notify(w, outsider, target, Location.Invalid, 5, null));        // Sigil: nothing looks in from outside
        Assert.False(ForkScry.Notify(w, pc, target, Location.Invalid, 5, null));             // someone already in the city can
    }

    [DataFact]
    public void OnlyThoseWhoSeeTheInvisiblePerceiveASensor()
    {
        var (w, area, pc) = Make();
        var plain = Person(w, area, "Plain", 40);
        var seer = Person(w, area, "Sharp", 41);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = CombatK.EffectTrueSeeing, SubType = k.Magical }, k.Permanent, seer, 0);
        var sensor = ForkRemoteView.Of(w).Start(pc, plain, Location.Invalid, 0)!;
        sensor.Position = new Vector3(40.5f, 15, 0);                           // on the clear line between the two
        var perception = w.System<PerceptionSystem>();
        perception.Update(sensor);
        perception.Update(plain);
        perception.Update(seer);
        Assert.DoesNotContain(sensor.Id, plain.Society.Seen);
        Assert.DoesNotContain(sensor.Id, plain.Society.Heard);
        Assert.Contains(sensor.Id, seer.Society.Seen);
        Assert.DoesNotContain(sensor.Id, seer.Society.Heard);
    }

    [DataFact]
    public void ASensorIsNoticedByASpotCheckAgainstItsHideStillOrMoving()     // 接口 520
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        var keen = Person(w, area, "Keen", 40);
        var plain = Person(w, area, "Plain", 41);
        plain.Abilities[NwRules.AbilityInt] = 3;                                 // no Intelligence to speak of: the Spot check doesn't ask
        keen.Skills[OpenWinter.Game.Skills.SkillIds.Spot] = 60;
        plain.Skills[OpenWinter.Game.Skills.SkillIds.Spot] = 60;
        var sensor = view.Start(pc, keen, Location.Invalid, 0)!;
        ForkRemoteView.Dice = () => 10;
        try
        {
            Assert.True(view.SpotNotice(sensor, 100, 0));                         // hard to see while still, easy while moving
            view.Step(0.1f);
            Assert.False(keen.Locals.Objects.ContainsKey(ForkRemoteView.NoticedLocal));   // still: 10 + Hide 100 against 10 + 60
            Assert.True(view.SpotNotice(sensor, 100, 0));
            keen.Position += new System.Numerics.Vector3(4, 0, 0);               // what it watches moves
            view.Step(0.1f);
        }
        finally { ForkRemoteView.Dice = null; }
        Assert.Equal(sensor.Id, keen.Locals.Objects.GetValueOrDefault(ForkRemoteView.NoticedLocal));
        Assert.Equal(sensor.Id, plain.Locals.Objects.GetValueOrDefault(ForkRemoteView.NoticedLocal));
        Assert.True(view.Configure(sensor, 20, -1, 0, 0));                        // the Intelligence check takes over again
    }

    [DataFact]
    public void ASensorCanBeNoticedDispelledAndBroken()
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        var sharp = Person(w, area, "Sharp", 40);
        var dull = Person(w, area, "Dull", 41);
        dull.Abilities[NwRules.AbilityInt] = 10;
        var fx = w.System<EffectSystem>();
        Assert.False(view.Configure(pc, 20, 5, 7, 0));                          // no view yet
        var sensor = view.Start(pc, sharp, Location.Invalid, 0)!;
        ForkRemoteView.Dice = () => 18;                                         // 18 + 2 = 20
        try
        {
            Assert.True(view.Configure(sensor, 20, 5, 7, 0));
            view.Step(0.1f);
        }
        finally { ForkRemoteView.Dice = null; }
        Assert.Equal(sensor.Id, sharp.Locals.Objects.GetValueOrDefault(ForkRemoteView.NoticedLocal));
        Assert.False(dull.Locals.Objects.ContainsKey(ForkRemoteView.NoticedLocal));
        var mark = Assert.Single(sensor.Effects, e => e.Tag == ForkRemoteView.SpellTag);
        Assert.Equal(7, mark.CasterLevel);
        Assert.False(sensor.Plot);
        Assert.NotNull(view.SensorOf(pc));
        fx.RemoveOnly(sensor, mark);                                            // dispelled
        view.Step(0.1f);
        Assert.Null(view.SensorOf(pc));
        Assert.Same(pc, pc.Player?.Creature);

        sensor = view.Start(pc, sharp, Location.Invalid, 0)!;
        Assert.True(view.Configure(pc, 0, -1, 0, 5));
        Assert.DoesNotContain(sensor.Effects, e => e.Type == CombatK.EffectEthereal);
        sensor.CurrentHitPoints -= 4;
        view.Step(0.1f);
        Assert.NotNull(view.SensorOf(pc));
        sensor.CurrentHitPoints -= 1;
        view.Step(0.1f);
        Assert.Null(view.SensorOf(pc));
    }

    [DataFact]
    public void ASensorLeftBehindByAViewCannotBeFoundOrHarmed()
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        var seer = Person(w, area, "Sharp", 41);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = CombatK.EffectTrueSeeing, SubType = k.Magical }, k.Permanent, seer, 0);
        var sensor = view.Start(pc, null, seer.Location, 0)!;
        Assert.True(view.Configure(pc, 0, 5, 7, 5));                            // dispellable and breakable
        sensor.Position = new Vector3(40.5f, 15, 0);
        var perception = w.System<PerceptionSystem>();
        perception.Update(seer);
        Assert.Contains(sensor.Id, seer.Society.Seen);
        Assert.True(view.End(pc, "manifested"));                                // 接口 313: it lingers
        Assert.False(sensor.IsDestroyed || sensor.Destroying);
        Assert.Null(view.SensorOf(pc));
        perception.Update(seer);
        Assert.DoesNotContain(sensor.Id, seer.Society.Seen);
        Assert.DoesNotContain(sensor.Id, seer.Society.Heard);
        Assert.False(view.Configure(sensor, 0, -1, 0, 5));
        int whole = sensor.CurrentHitPoints;
        HitPoints.Damage(w, sensor, seer.Id, 100, CombatK.DamageMagical);
        Assert.Equal(whole, sensor.CurrentHitPoints);
        foreach (var mark in sensor.Effects.Where(e => e.Tag == ForkRemoteView.SpellTag).ToList())
            w.System<EffectSystem>().RemoveOnly(sensor, mark);                  // dispelling it changes nothing
        view.Step(0.1f);
        Assert.False(sensor.IsDestroyed || sensor.Destroying);
        for (int i = 0; i <= ForkRemoteView.LingerSeconds; i++) w.Step(1f);
        Assert.True(sensor.IsDestroyed || sensor.Destroying);
    }

    [DataFact]
    public void ThoseWhoNoticedASensorPerceiveItAndItsPowersAtItselfAreTheBodys()     // 接口 328
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        var sharp = Person(w, area, "Sharp", 41);
        var plain = Person(w, area, "Plain", 42);
        plain.Abilities[NwRules.AbilityInt] = 10;
        var sensor = view.Start(pc, null, sharp.Location, 0)!;
        sensor.Position = new Vector3(40.5f, 15, 0);
        ForkRemoteView.Dice = () => 18;
        try
        {
            Assert.True(view.Configure(pc, 20, 5, 7, 5));
            view.Step(0.1f);
        }
        finally { ForkRemoteView.Dice = null; }
        Assert.True(ForkRemoteView.Noticed(sharp, sensor));
        Assert.False(ForkRemoteView.Noticed(plain, sensor));
        var perception = w.System<PerceptionSystem>();
        perception.Update(sharp);
        perception.Update(plain);
        Assert.Contains(sensor.Id, sharp.Society.Seen);                         // it may now be targeted
        Assert.DoesNotContain(sensor.Id, sharp.Society.Heard);
        Assert.DoesNotContain(sensor.Id, plain.Society.Seen);

        // A power the sensor manifests at itself goes onto the body; one at another stays the sensor's.
        sensor.Locals.Ints["OW_PSI_ML"] = 9;
        pc.Locals.Ints["OW_PSI_PEN"] = 4;                                        // stale from an earlier power
        var at = new OpenWinter.Game.Objects.SpellCastInfo { SpellId = 1, Target = sharp.Id };
        Assert.Same(sensor, ForkRemoteView.OntoBody(w, sensor, at));
        Assert.Equal(sharp.Id, at.Target);
        var self = new OpenWinter.Game.Objects.SpellCastInfo { SpellId = 1, Target = sensor.Id };
        Assert.Same(pc, ForkRemoteView.OntoBody(w, sensor, self));
        Assert.Equal(pc.Id, self.Target);
        Assert.Equal(pc.Area?.Id, self.TargetLocation.Area);
        Assert.Equal(9, pc.Locals.Ints["OW_PSI_ML"]);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_PSI_PEN"));
        var own = new OpenWinter.Game.Objects.SpellCastInfo { SpellId = 1, Target = pc.Id };
        Assert.Same(pc, ForkRemoteView.OntoBody(w, pc, own));                    // not a sensor: unchanged
    }

    [DataFact]
    public void WindowsOfTheBodyAndTheSensorWorkDuringAView()
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        var nui = w.System<NuiService>();
        int before = nui.Create(pc, null, "w1", "body", "");
        Assert.True(before > 0);
        var sensor = view.Start(pc, null, pc.Location, 0)!;
        Assert.False(pc.HasPlayer);
        int during = nui.Create(pc, null, "w2", "later", "");
        Assert.True(during > 0);
        int onSensor = nui.Create(sensor, null, "w3", "sensor", "");
        Assert.True(onSensor > 0);
        nui.ClientSetBind(sensor, before, "text", System.Text.Json.Nodes.JsonValue.Create("a"));   // the client speaks as the sensor
        Assert.Equal("a", nui.GetBind(pc, before, "text")!.GetValue<string>());
        nui.HandleEvent(sensor, during, "close", "", -1, null);
        Assert.Null(nui.Get(pc, during));
        view.End(pc);
        Assert.Empty(nui.Windows(sensor));
        Assert.NotNull(nui.Get(pc, before));
    }

    static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
    }

    [DataFact]
    public void ScriptsHearOfScryingStopItAndUseTheNewFunctions()
    {
        using var s = ForkManeuversTests.Grapples();
        var w = s.W;
        var target = s.Foe(1.2f, 0);
        var watcher = s.Foe(2f, 1f);
        watcher.Locals.Ints[ForkScry.WatchLocal] = 60;
        var item = new Item();
        w.Register(item);
        Script(w, "t_scry", "void main() { object m = GetModule(); NWNXPushString(\"KIND\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); string k = NWNXPopString(); SetLocalString(m, \"log\", GetLocalString(m, \"log\") + ObjectToString(OBJECT_SELF) + \"=\" + k + \";\"); if (GetLocalInt(m, \"block\")) NWNXCall(\"NWNX_Events\", \"SkipEvent\"); }");
        var reg = w.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_scry"));
        reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(ForkScry.Event));
        Assert.True(reg.Call("Events", "SubscribeEvent"));
        Script(w, "t_use", "void main() { object m = GetModule(); object t = GetLocalObject(m, \"t\"); object i = GetLocalObject(m, \"i\"); SetLocalInt(m, \"blocked\", OW_NotifyScry(OBJECT_SELF, t, GetLocation(t), 5)); SetLocalInt(m, \"view\", OW_ViewSensorSet(OBJECT_SELF)); SetLocalInt(m, \"set\", OW_ItemLinkSet(i, t, OW_LINK_BODY)); SetLocalInt(m, \"kind\", OW_ItemLinkKind(i, t)); SetLocalObject(m, \"who\", OW_ItemLinkCreature(i)); ApplyEffectToObject(DURATION_TYPE_PERMANENT, OW_EffectRangedWind(EffectLinkEffects(EffectACIncrease(1), EffectACDecrease(1, AC_ARMOUR_ENCHANTMENT_BONUS)), 4), OBJECT_SELF); }");
        var m = w.Module.Locals;
        m.Objects["t"] = target.Id;
        m.Objects["i"] = item.Id;
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var shot = rules.Context(s.Pc, target, null, false, s.Combat.Dice);
        shot.Ranged = true;
        int calm = rules.SituationAttackModifier(shot);
        w.Scripts!.Run("t_use", s.Pc.Id);
        Assert.Equal(0, m.Ints.GetValueOrDefault("blocked"));
        Assert.Contains($"{target.Id:x}=script;", m.Strings["log"]);
        Assert.Contains($"{watcher.Id:x}=script;", m.Strings["log"]);
        Assert.Equal(2, m.Ints["view"]);                                       // nothing viewed
        Assert.Equal(1, m.Ints["set"]);
        Assert.Equal(ForkItemLink.Body, m.Ints["kind"]);
        Assert.Equal(target.Id, m.Objects["who"]);
        Assert.Equal(4, ForkRangedWind.Of(s.Pc, target));
        Assert.Equal(calm - 4, rules.SituationAttackModifier(shot));
        shot.Ranged = false;
        Assert.Equal(0, ForkRangedWind.Penalty(shot));

        m.Ints["block"] = 1;
        w.Scripts.Run("t_use", s.Pc.Id);
        Assert.Equal(1, m.Ints["blocked"]);
        Assert.Null(ForkRemoteView.Of(w).Start(s.Pc, target, Location.Invalid, 0));   // a view is stopped too
        Assert.Null(ForkRemoteView.Of(w).SensorOf(s.Pc));
    }

    [DataFact]
    public void AnItemTiedToACreatureTellsHowClosely()
    {
        var (w, area, pc) = Make();
        var mark = Person(w, area, "Mark", 40, "MARK");
        var other = Person(w, area, "Other", 41, "OTHER");
        var portrait = new Item();
        var hair = new Item();
        w.Register(portrait);
        w.Register(hair);
        Assert.False(ForkItemLink.Set(w, portrait, mark, 4));
        Assert.True(ForkItemLink.Set(w, portrait, mark, ForkItemLink.Likeness));
        Assert.True(ForkItemLink.Set(w, hair, mark, ForkItemLink.Body));
        pc.Inventory.Add(portrait);
        Assert.Equal(ForkItemLink.Likeness, ForkItemLink.Best(w, pc, mark));
        pc.Inventory.Add(hair);
        Assert.Equal(ForkItemLink.Body, ForkItemLink.Best(w, pc, mark));
        Assert.Equal(ForkItemLink.None, ForkItemLink.Best(w, pc, other));
        Assert.Same(mark, ForkItemLink.Of(w, hair));
        Assert.True(ForkItemLink.Set(w, hair, null, ForkItemLink.None));
        Assert.Null(ForkItemLink.Of(w, hair));
    }

    [DataFact]
    public void TheWorstWindOnEitherSideOrTheAreaCounts()
    {
        var (w, area, attacker) = Make();
        var target = Person(w, area, "Target", 40);
        Assert.Equal(0, ForkRangedWind.Of(attacker, target));
        attacker.Effects.Add(ForkRangedWind.Mark(new Effect(), 2));
        target.Effects.Add(ForkRangedWind.Mark(new Effect(), 4));
        Assert.Equal(4, ForkRangedWind.Of(attacker, target));
        Assert.Equal(2, ForkRangedWind.Of(attacker, null));
        target.Effects.Add(ForkRangedWind.Mark(new Effect(), -5));
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(attacker, target));
        var alone = Person(w, area, "Alone", 41);
        area.Locals.Ints[ForkRangedWind.AreaLocal] = 4;
        Assert.Equal(4, ForkRangedWind.Of(alone, null));
        area.Locals.Ints[ForkRangedWind.AreaLocal] = -1;
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(alone, null));
    }

    [DataFact]
    public void AShotThroughAZoneOfWindTakesItsWind()                                      // 接口 327
    {
        var (w, area, attacker) = Make();                                         // at x 30
        var target = Person(w, area, "Target", 50);
        var aside = new Placeable();
        w.AddToArea(aside, area, new Vector3(40, 20, 0), 0, exact: true, enterEvent: false);
        aside.Locals.Ints[ForkRangedWind.ZoneLocal] = 4;
        aside.Locals.Floats[ForkRangedWind.ZoneRadiusLocal] = 3;                  // 5 m off the line
        Assert.Equal(0, ForkRangedWind.Of(attacker, target));
        aside.Locals.Floats[ForkRangedWind.ZoneRadiusLocal] = 5.5f;
        Assert.Equal(4, ForkRangedWind.Of(attacker, target));
        Assert.Equal(0, ForkRangedWind.Of(attacker, null));
        var behind = Person(w, area, "Behind", 20);                               // the line from 30 to 20 misses it
        Assert.Equal(0, ForkRangedWind.Of(attacker, behind));

        var cloud = new AreaOfEffect { Radius = 2 };                              // its own shape, no radius local
        w.AddToArea(cloud, area, new Vector3(45, 16, 0), 0, exact: true, enterEvent: false);
        cloud.Locals.Ints[ForkRangedWind.ZoneLocal] = -1;
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(attacker, target));
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(target, attacker));
        cloud.Position = new Vector3(45, 18, 0);
        Assert.Equal(4, ForkRangedWind.Of(attacker, target));
    }

    [DataFact]
    public void AWindWallIsASegmentThatStopsNormalMissilesButNotMassiveOnes()               // 接口 524
    {
        var (w, area, attacker) = Make();                                         // at x 30
        var target = Person(w, area, "Target", 50);
        var wall = new Placeable();
        w.AddToArea(wall, area, new Vector3(40, attacker.Position.Y, 0), 0, exact: true, enterEvent: false);
        wall.Locals.Ints[ForkRangedWind.ZoneLocal] = -1;                          // nothing normal gets through
        wall.Locals.Floats[ForkRangedWind.ZoneLengthLocal] = 10;
        wall.FacingDegrees = 90;                                                  // across the line of the shot
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(attacker, target));
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(target, attacker));
        wall.FacingDegrees = 0;                                                   // along it: the shot runs beside it
        Assert.Equal(0, ForkRangedWind.Of(attacker, target));
        wall.FacingDegrees = 90;
        wall.Position = new Vector3(40, attacker.Position.Y + 8, 0);              // 10 m long reaches only 5 m to either side
        Assert.Equal(0, ForkRangedWind.Of(attacker, target));
        wall.Position = new Vector3(40, attacker.Position.Y + 4, 0);
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(attacker, target));

        var boulder = new Item();
        boulder.Locals.Ints[ForkRangedWind.MassiveLocal] = 1;
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(attacker, target, boulder));   // a wall for everything…
        wall.Locals.Ints[ForkRangedWind.ZoneNormalLocal] = 1;                     // …a wind wall for normal missiles only
        Assert.Equal(0, ForkRangedWind.Of(attacker, target, boulder));
        Assert.Equal(ForkRangedWind.Impossible, ForkRangedWind.Of(attacker, target, new Item()));
    }

    [DataFact]
    public void TheWindTakesSomeCreaturesAsSmallerOrBlowsThemAway()                         // 接口 323
    {
        var (w, area, pc) = Make();
        pc.Size = 3;                                                              // Medium
        Assert.Equal(ForkWindBlown.None, ForkWindBlown.Effect(pc, ForkWindBlown.Strong));
        Assert.Equal(ForkWindBlown.Checked, ForkWindBlown.Effect(pc, ForkWindBlown.Severe));
        Assert.Equal(ForkWindBlown.KnockedDown, ForkWindBlown.Effect(pc, ForkWindBlown.Windstorm));
        Assert.Equal(ForkWindBlown.BlownAway, ForkWindBlown.Effect(pc, ForkWindBlown.Hurricane));
        pc.Locals.Ints[ForkWindBlown.SizeLocal] = 2;                              // as Tiny
        Assert.Equal(1, ForkWindBlown.Size(pc));
        Assert.Equal(ForkWindBlown.KnockedDown, ForkWindBlown.Effect(pc, ForkWindBlown.Strong));
        Assert.Equal(ForkWindBlown.BlownAway, ForkWindBlown.Effect(pc, ForkWindBlown.Severe));
        pc.Locals.Ints.Remove(ForkWindBlown.SizeLocal);
        pc.Locals.Ints[ForkWindBlown.BlownLocal] = 1;
        Assert.Equal(ForkWindBlown.None, ForkWindBlown.Effect(pc, ForkWindBlown.Moderate));
        Assert.Equal(ForkWindBlown.BlownAway, ForkWindBlown.Effect(pc, ForkWindBlown.Strong));
        Assert.Equal(10, ForkWindBlown.SaveDc(ForkWindBlown.Strong));
        Assert.Equal(30, ForkWindBlown.SaveDc(ForkWindBlown.Tornado));
    }
}
