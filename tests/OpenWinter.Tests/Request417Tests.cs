using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 417 (the rest of 415: walls, one-time misses, hoisting, secret doors, second viewpoint, illusions) and the ranged-only reduction that already worked.</summary>
public class Request417Tests
{
    const int Fighter = 4, Longsword = 1;

    sealed class Output : IWorldOutput
    {
        public readonly List<(string Kind, object Data)> Notifies = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) => Notifies.Add((kind, data));
    }

    static (World W, Area Area, Output Out) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        var output = new Output();
        w.Output = output;
        w.Register(w.Module);
        var area = new Area { ResRef = "r417", Tag = "r417", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        w.Factions.SetFactionReputation(FactionTable.Hostile, FactionTable.Defender, 0);
        w.Factions.SetFactionReputation(FactionTable.Defender, FactionTable.Hostile, 0);
        return (w, area, output);
    }

    static Creature Person(World w, Area area, Vector3 at, int faction = FactionTable.Defender)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        c.Race = 6;
        c.MaxHitPoints = c.CurrentHitPoints = 100;
        c.Faction = faction;
        c.Feats.AddRange(new[] { 44, 45, 46 });
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        c.Size = 3;
        w.AddToArea(c, area, at, 0);
        return c;
    }

    static Placeable Wall(World w, Area area)
    {
        var p = new Placeable();
        w.Register(p);
        w.AddToArea(p, area, new Vector3(20, 10, 0), 0);
        p.FacingDegrees = 90;
        Assert.True(w.System<ForkWall>().Make(p, 6, 3, 0.05f, 30, 0));
        return p;
    }

    // ------------------------------------------------------------------ 7: walls

    [DataFact]
    public void AWallCanBeDrawnAsNothingAndStillStops()
    {
        var (w, area, _) = Make();
        var rule = w.System<ForkWall>();
        var p = Wall(w, area);
        Assert.False(ForkWall.Of(p)!.Value.Invisible);
        Assert.True(rule.Invisible(p, true));
        Assert.True(ForkWall.Of(p)!.Value.Invisible);
        Assert.True(ForkWall.Of(p)!.Value.BlocksMovement);
        Assert.True(area.Walkmesh.Trace(new(5, 10, 0), new(30, 10, 0)) < 0.999f);

        // Letting sight through later doesn't draw it again.
        Assert.True(rule.Blocking(p, true, false));
        Assert.True(ForkWall.Of(p)!.Value.Invisible);
        Assert.False(ForkWall.Of(p)!.Value.BlocksSight);
        Assert.True(rule.Invisible(p, false));
        Assert.False(ForkWall.Of(p)!.Value.Invisible);
        Assert.False(ForkWall.Of(p)!.Value.BlocksSight);
        Assert.False(rule.Invisible(new Placeable(), true));        // not a wall
    }

    [DataFact]
    public void ASpellInTheListBringsAWallDownAndDamageItFearsIsScaled()
    {
        var (w, area, _) = Make();
        var rule = w.System<ForkWall>();
        var p = Wall(w, area);
        Assert.True(rule.SetBreakers(p, "12, 34"));
        Assert.False(rule.SetBreakers(p, "12,x"));
        Assert.Equal(new[] { 12, 34 }, ForkWall.Breakers(p).ToArray());
        Assert.False(rule.BreakBy(p, 99));
        Assert.False(p.IsDestroyed);

        // Damage from a breaker leaves nothing, damage from another spell is what it was.
        var plain = new Dictionary<int, int> { [CombatK.DamageMagical] = 3 };
        Assert.Same(plain, ForkWall.Taken(p, 5, plain));
        Assert.True(ForkWall.Taken(p, 34, plain)[CombatK.DamageMagical] > p.CurrentHitPoints);

        Assert.True(rule.SetWeakness(p, CombatK.DamageAcid, 200));
        var acid = new Dictionary<int, int> { [CombatK.DamageAcid] = 7, [CombatK.DamageFire] = 7 };
        var taken = ForkWall.Taken(p, 5, acid);
        Assert.Equal((14, 7), (taken[CombatK.DamageAcid], taken[CombatK.DamageFire]));
        Assert.True(rule.SetWeakness(p, CombatK.DamageAcid, 100));      // the row goes
        Assert.Same(acid, ForkWall.Taken(p, 5, acid));
        Assert.False(rule.SetWeakness(p, 0, 50));

        // Through the game's own damage.
        int before = p.CurrentHitPoints;
        HitPoints.Damage(w, p, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageMagical] = 1 }, 0, spellId: 7);
        Assert.Equal(before - 1, p.CurrentHitPoints);
        HitPoints.Damage(w, p, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageMagical] = 1 }, 0, spellId: 12);
        Assert.True(p.CurrentHitPoints <= 0 || p.IsDestroyed);

        var q = Wall(w, area);
        Assert.True(rule.SetBreakers(q, "34"));
        Assert.True(rule.BreakBy(q, 34));
        Assert.True(q.IsDestroyed);
    }

    // ------------------------------------------------------------------ 8: ranged-only reduction (already there)

    [DataFact]
    public void AReductionMadeForShotsStopsOnlyShots()
    {
        var (w, area, _) = Make();
        var target = Person(w, area, new(10, 10, 0), FactionTable.Hostile);
        var dr = new Effect { Type = EffectConstants.Of(w).DamageReduction, DurationType = 2 };
        dr.Ints[0] = 10;    // soaks 10
        dr.Ints[1] = 1;     // 10/magic
        dr.Ints[3] = 1;     // only against ranged attacks
        target.Effects.Add(dr);
        var blow = new Dictionary<int, int> { [CombatK.DamageSlashing] = 15 };

        int hp = target.CurrentHitPoints;
        HitPoints.Damage(w, target, GameObject.InvalidId, blow, 0, ranged: false);
        Assert.Equal(hp - 15, target.CurrentHitPoints);
        hp = target.CurrentHitPoints;
        HitPoints.Damage(w, target, GameObject.InvalidId, blow, 0, ranged: true);
        Assert.Equal(hp - 5, target.CurrentHitPoints);
    }

    // ------------------------------------------------------------------ 9: one miss

    [DataFact]
    public void AKeptMissTurnsTheNextHitAsideOnce()
    {
        var (w, area, _) = Make();
        var combat = w.System<CombatSystem>();
        var a = Person(w, area, new(10, 10, 0));
        var t = Person(w, area, new(11, 10, 0), FactionTable.Hostile);
        var sword = new Item { BaseItem = Longsword, StackSize = 1, ResRef = "r417sw", Tag = "r417sw" };
        w.Register(sword);
        a.Equipment[EquipSlot.RightHand] = sword;
        sword.Possessor = a.Id;
        var rules = (CreatureCombatRules)combat.Rules;
        AttackContext Ctx() => rules.Context(a, t, rules.Weapons(a).Main, false, combat.Dice);

        int Kept() => t.Effects.Count(e => e.Strings.Length > 3 && e.Strings[3]?.StartsWith(ForkOnceEffect.Mark) == true);
        void Give(Effect e) => w.System<EffectSystem>().Apply(e, EffectConstants.Of(w).Permanent, t, 0);

        Give(ForkOnceEffect.MissOnce(w, ForkOnceEffect.MissMelee));
        Assert.Equal(1, Kept());
        combat.Dice = new ScriptedDice(7, 15, 6);
        var o = combat.Resolve(Ctx());
        Assert.False(o.Hit);
        Assert.Equal(0, Kept());                                // spent
        combat.Dice = new ScriptedDice(7, 15, 6);
        Assert.True(combat.Resolve(Ctx()).Hit);

        // A ranged kind doesn't answer a melee blow and isn't spent by it.
        Give(ForkOnceEffect.MissOnce(w, ForkOnceEffect.MissRanged));
        combat.Dice = new ScriptedDice(7, 15, 6);
        Assert.True(combat.Resolve(Ctx()).Hit);
        Assert.Equal(1, Kept());
        Assert.False(ForkOnceEffect.TakeMiss(w, t, ForkOnceEffect.MissMelee));
        Assert.True(ForkOnceEffect.TakeMiss(w, t, ForkOnceEffect.MissRanged));
        Assert.False(ForkOnceEffect.TakeMiss(w, t, ForkOnceEffect.MissRanged));
        Assert.Equal(0, Kept());

        // None given covers every kind, touch attacks included.
        Give(ForkOnceEffect.MissOnce(w, 0));
        combat.Dice = new ScriptedDice(7, 20, 20);
        Assert.Equal(0, combat.TouchAttack(a, t, false, false));
        combat.Dice = new ScriptedDice(7, 20, 20);
        Assert.NotEqual(0, combat.TouchAttack(a, t, false, false));
    }

    // ------------------------------------------------------------------ 10: hoisting

    [DataFact]
    public void ACreatureIsHoistedMovedAndDropped()
    {
        var (w, area, _) = Make();
        var c = Person(w, area, new(10, 10, 0));
        Assert.Equal(ForkHoist.NotHoisted, ForkHoist.Drop(w, c));
        Assert.Equal(ForkHoist.Lifted, ForkHoist.Lift(w, c, 45));
        Assert.True(ForkHoist.IsHoisted(c));
        Assert.Equal(137, c.Locals.Ints[CreatureRules.FlyLocal]);
        Assert.True(CreatureRules.IsFlying(c));

        Assert.Equal(1, ForkHoist.Carry(w, c, area, new Vector3(20, 12, 0)));
        Assert.Equal(20, c.Position.X, 1);
        Assert.Equal(12, c.Position.Y, 1);
        Assert.True(ForkHoist.IsHoisted(c));
        Assert.Equal(ForkHoist.NoPlace, ForkHoist.Carry(w, c, area, new Vector3(5000, 5000, 0)));
        Assert.Equal(ForkHoist.OtherArea, ForkHoist.Carry(w, c, new Area(), new Vector3(20, 12, 0)));

        c.FlightAltitude = 13.7f;               // the engine has brought it up
        int hp = c.CurrentHitPoints;
        int hurt = ForkHoist.Drop(w, c);
        Assert.InRange(hurt, 4, 24);            // 45 feet: 4d6
        Assert.Equal(hp - hurt, c.CurrentHitPoints);
        Assert.False(ForkHoist.IsHoisted(c));
        Assert.False(c.Locals.Ints.ContainsKey(CreatureRules.FlyLocal));
        Assert.Equal(0, c.FlightAltitude);
        Assert.Equal(ForkHoist.NotHoisted, ForkHoist.Drop(w, c));
    }

    [DataFact]
    public void AFlierIsNotHoistedAndFeatherFallIsGentle()
    {
        var (w, area, _) = Make();
        var flier = Person(w, area, new(10, 10, 0));
        flier.Locals.Ints[CreatureRules.FlyLocal] = 30;
        Assert.Equal(ForkHoist.FliesItself, ForkHoist.Lift(w, flier, 30));
        Assert.False(ForkHoist.IsHoisted(flier));

        var c = Person(w, area, new(12, 10, 0));
        Assert.Equal(ForkHoist.Lifted, ForkHoist.Lift(w, c, 100));
        var feather = new Effect { Type = EffectConstants.Of(w).Icon, DurationType = 2, Tag = ForkFlight.FeatherTag };
        c.Effects.Add(feather);
        c.FlightAltitude = 30;
        int hp = c.CurrentHitPoints;
        Assert.Equal(0, ForkHoist.Drop(w, c));
        Assert.Equal(hp, c.CurrentHitPoints);

        // Lifting to 0 feet puts it back.
        Assert.Equal(ForkHoist.Lifted, ForkHoist.Lift(w, c, 20));
        Assert.Equal(ForkHoist.Lifted, ForkHoist.Lift(w, c, 0));
        Assert.False(ForkHoist.IsHoisted(c));
    }

    // ------------------------------------------------------------------ 11: secrets

    [DataFact]
    public void ASecretObjectIsHiddenUntilFound()
    {
        var (w, area, _) = Make();
        var rule = w.System<ForkHiddenThings>();
        var door = new Door();
        w.Register(door);
        w.AddToArea(door, area, new Vector3(15, 10, 0), 0);
        var plain = new Placeable();
        w.Register(plain);
        w.AddToArea(plain, area, new Vector3(40, 10, 0), 0);

        Assert.False(ForkHiddenThings.IsHidden(door));
        Assert.Equal(-1, rule.Found(door, null));                   // not a secret one
        Assert.True(rule.Mark(door, 20));
        Assert.True(ForkHiddenThings.IsHidden(door));
        Assert.False(rule.Mark(new Creature(), 20));

        // Searching: the party's people near it roll; far ones and others don't.
        var finder = Person(w, area, new(14, 10, 0), FactionTable.PlayerFaction);
        var far = Person(w, area, new(40, 10, 0), FactionTable.PlayerFaction);
        var rolls = new List<(uint, int)>();
        bool pass = false;
        ForkHiddenThings.Check = (c, dc) => { rolls.Add((c.Id, dc)); return pass; };
        try
        {
            rule.Step(3f);
            Assert.True(ForkHiddenThings.IsHidden(door));                 // rolled, failed
            Assert.Equal(new[] { (finder.Id, 20) }, rolls);
            rule.Step(3f);
            Assert.Single(rolls);                                   // not again within a round
            pass = true;
            w.Step(7f);                                             // the round is over
            rule.Step(3f);
            Assert.False(ForkHiddenThings.IsHidden(door));
        }
        finally { ForkHiddenThings.Check = null; }
        Assert.Equal(1, door.Locals.Ints[ForkHiddenThings.FoundLocal]);
        Assert.Equal(2, rule.Found(door, finder));
        Assert.DoesNotContain(rolls, r => r.Item1 == far.Id);

        Assert.True(rule.Mark(door, 0));                            // plain again
        Assert.False(door.Locals.Ints.ContainsKey(ForkHiddenThings.DcLocal));
        Assert.False(ForkHiddenThings.IsHidden(door));
        Assert.True(rule.Mark(plain, 25));
        Assert.Equal(1, rule.Found(plain, null));
    }

    [DataFact]
    public void APlayersClientIsNotToldOfASecretObject()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Searcher");
        var w = f.Server.World; var pc = session.Creature!;
        var door = new Door();
        w.Register(door);
        w.AddToArea(door, pc.Area!, pc.Position + new Vector3(30, 0, 0), 0);
        Assert.True(OpenWinter.Game.GameServer.Perceives(w, pc, door));
        w.System<ForkHiddenThings>().Mark(door, 30);
        Assert.False(OpenWinter.Game.GameServer.Perceives(w, pc, door));
        w.System<ForkHiddenThings>().Found(door, pc);
        Assert.True(OpenWinter.Game.GameServer.Perceives(w, pc, door));
    }

    [DataFact]
    public void HiddenFromClientsGivesReasonBits()
    {
        var (w, area, _) = Make();
        var rule = w.System<ForkHiddenThings>();
        var door = new Door();
        w.Register(door);
        w.AddToArea(door, area, new Vector3(15, 10, 0), 0);
        var plc = new Placeable { Appearance = 157 };
        w.Register(plc);
        w.AddToArea(plc, area, new Vector3(40, 10, 0), 0);

        Assert.Equal(0, ForkHiddenThings.HiddenBits(w, door));
        plc.Appearance = 479;                                        // placeables.2da: InvisObj
        Assert.Equal(ForkHiddenThings.ByAppearance, ForkHiddenThings.HiddenBits(w, plc));
        plc.Appearance = 15107;                                      // a light with no model is still drawn
        Assert.Equal(0, ForkHiddenThings.HiddenBits(w, plc));
        rule.Mark(door, 20);
        Assert.Equal(ForkHiddenThings.BySecret, ForkHiddenThings.HiddenBits(w, door));
        w.System<OpenWinter.Game.Players.VisibilityOverrides>().Set(GameObject.InvalidId, door.Id, OpenWinter.Game.Players.VisibilityOverrides.HiddenAlways);
        Assert.Equal(ForkHiddenThings.BySecret | ForkHiddenThings.ByScript, ForkHiddenThings.HiddenBits(w, door));
        rule.Found(door, null);
        Assert.Equal(ForkHiddenThings.ByScript, ForkHiddenThings.HiddenBits(w, door));
        w.System<OpenWinter.Game.Players.VisibilityOverrides>().Set(GameObject.InvalidId, door.Id, OpenWinter.Game.Players.VisibilityOverrides.AlwaysVisible);
        Assert.Equal(0, ForkHiddenThings.HiddenBits(w, door));
    }

    // ------------------------------------------------------------------ 12, 13: notifications

    [DataFact]
    public void TheViewpointSaysWhereTheEyesAre()
    {
        var (w, area, _) = Make();
        var pc = Person(w, area, new(10, 10, 0));
        var eye = Person(w, area, new(22, 12, 0));
        eye.FlightAltitude = 2;
        Assert.Equal(0u, JsonSerializer.SerializeToElement(ForkViewpoint.Describe(w, pc)).GetProperty("eye").GetUInt32());
        pc.Locals.Objects[OpenWinter.Game.Players.ForkSeesWith.Local] = eye.Id;
        var json = JsonSerializer.SerializeToElement(ForkViewpoint.Describe(w, pc));
        Assert.Equal(eye.Id, json.GetProperty("eye").GetUInt32());
        Assert.Equal(22, json.GetProperty("x").GetSingle(), 2);
        Assert.Equal(12, json.GetProperty("y").GetSingle(), 2);
        Assert.Equal(2, json.GetProperty("z").GetSingle(), 2);
    }

    [DataFact]
    public void AnIllusionIsKeptAndSentUntilItEnds()
    {
        var (w, area, output) = Make();
        var rule = w.System<ForkIllusion>();
        Assert.Equal(-1, rule.Make(null, area, new(10, 10, 0), "smell", "x", 5, 0));
        Assert.Equal(0, rule.Make(null, area, new(10, 10, 0), "sound", "  ", 5, 0));
        int id = rule.Make(null, area, new(10, 10, 0), "Image", "nw_ogre", 5, 0);
        Assert.Equal(1, id);
        var begin = output.Notifies.Single(n => n.Kind == ForkIllusion.Begin);
        var json = JsonSerializer.SerializeToElement(begin.Data);
        Assert.Equal((1, "image", "nw_ogre"), (json.GetProperty("id").GetInt32(), json.GetProperty("kind").GetString(), json.GetProperty("text").GetString()));
        Assert.Equal(new uint[] { 1 }, rule.In(area).ToArray());

        Assert.True(rule.Finish(1));
        Assert.False(rule.Finish(1));
        Assert.Single(output.Notifies, n => n.Kind == ForkIllusion.End);
        Assert.Empty(rule.In(area));
    }
}
