using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>Skills package: ActionUseSkill, stealth and detect modes, trap search, Lore (compiled test scripts in tests/scripts/skill_*.nss).</summary>
public class SkillTests
{
    readonly ITestOutputHelper _out;
    public SkillTests(ITestOutputHelper output) { _out = output; }

    const int Commoner = 2, Hostile = 1;

    sealed class RecordingOutput : IWorldOutput
    {
        public readonly List<(string Kind, uint Subject, object Data, Creature? Player)> Notes = new();
        public readonly List<(Creature Pc, string Text)> Messages = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Messages.Add((pc, text));
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Notes.Add((kind, subject?.Id ?? GameObject.InvalidId, data, player));
    }

    sealed class Fixture
    {
        public required World World;
        public required Area Area;
        public required RecordingOutput Output;
        public readonly List<string> Log = new();
        public readonly Queue<int> Rolls = new();
        public SkillSystem Skills => World.System<SkillSystem>();
        public LocalVariables M => World.Module.Locals;
        public void Run(string script, GameObject self) => World.Scripts!.Run(script, self.Id);
        public void Tick(float seconds = 0.1f) { for (float t = 0; t < seconds - 1e-4f; t += 0.1f) World.Step(0.1f); }

        public Creature Spawn(string tag, float x, float y, int faction = Commoner, bool pc = false)
        {
            // Human (race 6): no racial ability adjustments.
            var c = new Creature { Tag = tag, Faction = faction, Race = 6, CurrentHitPoints = 20, MaxHitPoints = 20, PerceptionRange = 9, Name = new LocString(tag) };
            if (pc) c.Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, PlayerName = tag, Creature = c };
            World.AddToArea(c, Area, new Vector3(x, y, Area.Walkmesh.HighestGround(x, y) ?? 0), 0);
            CreatureRules.EnsureInit(World, c);
            return c;
        }

        /// <summary>OBJECT_SELF = <paramref name="user"/> runs ActionUseSkill; steps until the action is done.</summary>
        public void UseSkill(Creature user, int skill, GameObject? target, int sub = 0, Item? item = null)
        {
            user.Locals.Ints["skill"] = skill;
            user.Locals.Ints["skill_sub"] = sub;
            user.Locals.Objects["skill_target"] = target?.Id ?? GameObject.InvalidId;
            user.Locals.Objects["skill_item"] = item?.Id ?? GameObject.InvalidId;
            Run("skill_use", user);
            for (int i = 0; i < 100 && user.Actions.Count > 0; i++) World.Step(0.1f);
        }

        public Item Give(Creature c, string resref)
        {
            c.Locals.Strings["resref"] = resref;
            c.Locals.Ints["on_ground"] = 0;
            Run("skill_items", c);
            return World.Get<Item>(c.Locals.Objects["made"])!;
        }
    }

    static string ScriptsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests", "scripts"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tests", "scripts");
    }

    static readonly object Gate = new();
    static ResMan? _moduleRm;

    /// <summary>The module's resources (haks, 2DAs) plus the compiled test scripts.</summary>
    static ResMan ModuleResources()
    {
        lock (Gate)
        {
            if (_moduleRm != null) return _moduleRm;
            var rm = ResMan.ForModule(TestData.Paths, TestData.Config!.Module);
            rm.Add(new DirectorySource(ScriptsDir()));
            return _moduleRm = rm;
        }
    }

    Fixture Setup(World world, Area area)
    {
        var output = new RecordingOutput();
        world.Output = output;
        var f = new Fixture { World = world, Area = area, Output = output };
        world.Inventory.EnsureLoaded(); // as after the first world step
        world.Scripts!.Log = l => { f.Log.Add(l); _out.WriteLine(l); };
        // Deterministic dice: queued rolls first, then 10s; the perception's stealth dice are all 10s.
        f.Skills.Dice = sides => Math.Clamp(f.Rolls.Count > 0 ? f.Rolls.Dequeue() : 10, 1, Math.Max(1, sides));
        f.Skills.StealthDie = sides => Math.Min(10, sides);
        return f;
    }

    /// <summary>A module area (real doors and placeables) with scripts.</summary>
    Fixture ModuleArea(string resref)
    {
        var world = new World(ModuleResources());
        world.EnableScripts();
        world.Register(world.Module);
        world.Factions.Load(world.Resources);
        var area = new AreaLoader(world).Load(resref);
        world.Areas.Add(area);
        return Setup(world, area);
    }

    /// <summary>A 40 m flat area on the base game's data.</summary>
    Fixture FlatArea()
    {
        var rm = new ResMan(TestData.Paths);
        rm.Add(new DirectorySource(ScriptsDir()));
        rm.AddBaseGame();
        var world = new World(rm);
        world.EnableScripts();
        world.Register(world.Module);
        world.Factions.Load(rm);
        world.Factions.SetFactionReputation(Hostile, Commoner, 0);
        world.Factions.SetFactionReputation(Commoner, Hostile, 0);
        var area = new Area { ResRef = "skill_test", Tag = "skill_test", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        return Setup(world, area);
    }

    /// <summary>A 10 m square: land for x in 0..4 and 6..10, deep water between.</summary>
    Fixture PoolArea()
    {
        var rm = new ResMan(TestData.Paths);
        rm.Add(new DirectorySource(ScriptsDir()));
        rm.AddBaseGame();
        var world = new World(rm);
        world.EnableScripts();
        world.Register(world.Module);
        world.Factions.Load(rm);
        var area = new Area { ResRef = "pool_test", Tag = "pool_test", Width = 1, Height = 1 };
        world.Register(area);
        world.Areas.Add(area);
        void Strip(float x0, float x1, bool walkable)
        {
            area.Walkmesh.Add(new(x0, 0, 0), new(x1, 0, 0), new(x1, 10, 0), walkable ? 1 : 17, walkable, 0, !walkable);
            area.Walkmesh.Add(new(x0, 0, 0), new(x1, 10, 0), new(x0, 10, 0), walkable ? 1 : 17, walkable, 0, !walkable);
        }
        Strip(0, 4, true); Strip(4, 6, false); Strip(6, 10, true);
        return Setup(world, area);
    }

    [DataFact]
    public void AnyPlayerMaySwimUnderTabletopRulesAtHalfSpeedOnAPassedCheckAndNotAtAllUnderClassicRules()
    {
        var f = PoolArea();
        var player = f.Spawn("player", 5, 5, Commoner, pc: true);
        player.Position = new Vector3(5, 5, 0);
        var npc = f.Spawn("npc", 2, 5, Commoner);
        Assert.True(CreatureRules.CanSwim(f.World, player));
        Assert.False(CreatureRules.CanSwim(f.World, npc));          // only players
        Assert.True(CreatureRules.IsSwimming(f.World, player));
        Assert.Equal(1f, CreatureRules.SwimSpeedFactor(f.World, npc));
        // This round's check is already made (a pass, then a fail).
        int round = (int)(f.World.Time / 6.0);
        player.Locals.Ints[CreatureRules.LocalSwimRound] = round;
        player.Locals.Ints[CreatureRules.LocalSwimPass] = 1;
        Assert.Equal(0.5f, CreatureRules.SwimSpeedFactor(f.World, player));
        player.Locals.Ints[CreatureRules.LocalSwimPass] = 0;
        Assert.Equal(0f, CreatureRules.SwimSpeedFactor(f.World, player));
        // Classic rules: no race but the aquatic ones may swim.
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(CreatureRules.CanSwim(f.World, player));
        Assert.False(CreatureRules.IsSwimming(f.World, player));
    }

    [DataFact]
    public void ADisguiseTakesAnotherHumanoidsLooksAndTheOwnComeBackWhenItIsTakenOff()
    {
        var f = FlatArea();
        var me = f.Spawn("me", 10, 10, Commoner);
        var model = f.Spawn("model", 11, 10, Commoner);
        me.AppearanceType = 6; me.Gender = 0; me.Tail = 0; me.Wings = 0; me.BodyParts[0] = 11; me.Colors[0] = 3;
        model.AppearanceType = 1; model.Gender = 1; model.Tail = 2; model.Wings = 3; model.BodyParts[0] = 22; model.Colors[0] = 9;
        Assert.True(Disguise.CanImitate(f.World, me, model, out _));
        Disguise.Put(f.World, me, model, check: 17);
        Assert.True(Disguise.IsDisguised(me));
        Assert.Equal((1, 1, 2, 3, (ushort)22, (byte)9), (me.AppearanceType, (int)me.Gender, me.Tail, me.Wings, me.BodyParts[0], me.Colors[0]));
        Assert.Equal(17, me.Locals.Ints[Disguise.CheckLocal]);
        // Taking another look on top keeps the first, real one to go back to.
        var other = f.Spawn("other", 12, 10, Commoner);
        other.AppearanceType = 0; other.Gender = 0; other.BodyParts[0] = 33;
        Disguise.Put(f.World, me, other, check: 12);
        Assert.Equal((0, 33), (me.AppearanceType, (int)me.BodyParts[0]));
        Disguise.Remove(f.World, me);
        Assert.False(Disguise.IsDisguised(me));
        Assert.Equal((6, 0, 0, 0, (ushort)11, (byte)3), (me.AppearanceType, (int)me.Gender, me.Tail, me.Wings, me.BodyParts[0], me.Colors[0]));
        Assert.DoesNotContain(me.Locals.Ints.Keys, k => k.StartsWith("OW_DISG_"));
    }

    [DataFact]
    public void ADisguiseNeedsAHumanoidModelOfAboutTheSameSize()
    {
        var f = FlatArea();
        var me = f.Spawn("me", 10, 10, Commoner);
        var model = f.Spawn("model", 11, 10, Commoner);
        me.AppearanceType = 6;
        var appearances = f.World.Resources.TwoDA("appearance");
        int animal = Enumerable.Range(0, appearances.RowCount).First(i => !appearances.Get(i, "MODELTYPE").Equals("P", StringComparison.OrdinalIgnoreCase) && appearances.Get(i, "MODELTYPE").Length > 0);
        model.AppearanceType = animal; model.Race = 8;   // an animal
        Assert.False(Disguise.CanImitate(f.World, me, model, out var why));
        Assert.Contains("humanoid", why);
        Assert.False(Disguise.CanImitate(f.World, me, me, out _));
        model.AppearanceType = 1;
        Assert.True(Disguise.CanImitate(f.World, me, model, out _));
    }

    [Theory]
    [InlineData(1, -8)]
    [InlineData(2, -4)]
    [InlineData(3, 0)]
    [InlineData(4, 4)]
    [InlineData(5, 8)]
    public void AGrappleCheckAddsTheSizeModifier(int size, int modifier) => Assert.Equal(modifier, GrappleSystem.SizeModifier(size));

    [DataFact]
    public void AGrappleHoldsBothSidesTheHeldBreaksFreeOrIsCrushedAndClassicRulesHaveNone()
    {
        var f = FlatArea();
        var holder = f.Spawn("holder", 10, 10, Hostile);
        var held = f.Spawn("held", 11, 10, Commoner);
        var grapple = f.World.System<GrappleSystem>();
        bool Entangled(Creature c) => c.Effects.Any(e => e.Type == NwRules.EffectEntangle && e.Tag == GrappleSystem.HoldTag);

        Assert.False(grapple.Begin(holder, held, holderRoll: 1, heldRoll: 20));    // the attacked side wins: nothing
        Assert.Null(grapple.HolderOf(held));
        Assert.True(grapple.Begin(holder, held, holderRoll: 20, heldRoll: 1));
        Assert.Same(holder, grapple.HolderOf(held));
        Assert.True(grapple.IsHolding(holder));
        Assert.True(Entangled(holder) && Entangled(held));
        Assert.False(grapple.Begin(holder, f.Spawn("third", 12, 10, Commoner), holderRoll: 20, heldRoll: 1));   // already holding

        int hp = HitPoints.Current(held);
        grapple.Round(held, heldRoll: 1, holderRoll: 20, damageRoll: 3);          // the holder wins the round: it crushes
        Assert.True(HitPoints.Current(held) < hp);
        Assert.Same(holder, grapple.HolderOf(held));
        grapple.Round(held, heldRoll: 20, holderRoll: 1);                         // the held creature wins: free
        Assert.Null(grapple.HolderOf(held));
        Assert.False(Entangled(holder) || Entangled(held));

        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(grapple.Begin(holder, held, holderRoll: 20, heldRoll: 1));
    }

    [DataFact]
    public void ARequestFromAScriptStartsAGrappleAndWalkingAwayEndsIt()
    {
        var f = FlatArea();
        var holder = f.Spawn("holder", 10, 10, Hostile);
        var held = f.Spawn("held", 11, 10, Commoner);
        holder.Locals.Objects[GrappleSystem.RequestLocal] = held.Id;
        f.World.System<GrappleSystem>().Step(1f);
        var grapple = f.World.System<GrappleSystem>();
        Assert.False(holder.Locals.Objects.ContainsKey(GrappleSystem.RequestLocal));   // taken up
        if (grapple.HolderOf(held) != null)                                          // a random opposed check: held or not, the hold ends when they are apart
        {
            held.Position = new Vector3(20, 10, 0);
            grapple.Step(1f);
            Assert.Null(grapple.HolderOf(held));
        }
    }

    [DataFact]
    public void AHoldAndPrc8sGrappleNeverTakeTheSameCreature()
    {
        var f = FlatArea();
        var holder = f.Spawn("holder", 10, 10, Hostile);
        var held = f.Spawn("held", 11, 10, Commoner);
        var grapple = f.World.System<GrappleSystem>();
        held.Locals.Ints[GrappleSystem.PrcLocal] = 1;                                  // PRC8 has it
        Assert.False(grapple.Begin(holder, held, holderRoll: 20, heldRoll: 1));
        held.Locals.Ints.Remove(GrappleSystem.PrcLocal);
        Assert.True(grapple.Begin(holder, held, holderRoll: 20, heldRoll: 1));
        Assert.Equal(1, held.Locals.Ints[GrappleSystem.PrcLocal]);                     // PRC8 leaves it alone
        grapple.Release(holder);
        Assert.False(held.Locals.Ints.ContainsKey(GrappleSystem.PrcLocal) || holder.Locals.Ints.ContainsKey(GrappleSystem.PrcLocal));
        held.Locals.Ints[GrappleSystem.PrcLocal] = held.Locals.Ints[GrappleSystem.PrcMarkLocal] = 1;   // left over from a save
        Assert.True(grapple.Begin(holder, held, holderRoll: 20, heldRoll: 1));
    }

    [DataFact]
    public void DraggingMovesBothAtMostHalfTheGrapplersSpeed()
    {
        var f = FlatArea();
        var holder = f.Spawn("holder", 10, 10, Hostile);
        var held = f.Spawn("held", 11, 10, Commoner);
        var grapple = f.World.System<GrappleSystem>();
        Assert.True(grapple.Drag(holder, held, new Vector3(10, 11, 0)));               // nearer than half speed: all the way
        Assert.Equal(11, holder.Position.Y, 0.01f);
        Assert.Equal(new Vector2(11, 11), new Vector2(held.Position.X, held.Position.Y));
        var from = holder.Position;
        Assert.True(grapple.Drag(holder, held, new Vector3(10, 18, 0)));
        Assert.Equal(15 * 0.3048f, Vector3.Distance(from, holder.Position), 0.01f);     // 15 ft
        Assert.Equal(1f, Vector3.Distance(holder.Position, held.Position), 0.01f);
        held.Position = new Vector3(1, 1, 0);
        Assert.False(grapple.Drag(holder, held, new Vector3(10, 10, 0)));              // not in hand
    }

    [DataFact]
    public void AHeldCharacterChoosesToPinItsHolderOrToGetFree()
    {
        var f = FlatArea();
        var source = new MemorySource("grapple choices");
        source.Set(ResKey.Of("spells", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Label ImpactScript\r\n0  a zh_grap_pin\r\n1  b zh_grap_drag\r\n2  c zh_grap_auto\r\n"));
        f.World.Resources.AddFirst(source);
        var holder = f.Spawn("holder", 10, 10, Hostile);
        var held = f.Spawn("held", 11, 10, Commoner, pc: true);
        var grapple = f.World.System<GrappleSystem>();
        Assert.False(grapple.Choose(held, 0, held.Location));                           // not grappling
        holder.Locals.Ints[GrappleSystem.PrcLocal] = held.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        holder.Locals.Objects[GrappleSystem.PrcTargetLocal] = held.Id;
        Assert.True(grapple.Choose(held, 0, held.Location));
        Assert.Equal(holder.Id, held.Locals.Objects[GrappleSystem.HeldPinLocal]);
        Assert.True(grapple.Choose(held, 1, held.Location));                            // refused: nothing changes
        Assert.False(held.Locals.Locations.ContainsKey(GrappleSystem.DragToLocal));
        Assert.True(held.Locals.Objects.ContainsKey(GrappleSystem.HeldPinLocal));
        Assert.True(grapple.Choose(held, 2, held.Location));
        Assert.False(held.Locals.Objects.ContainsKey(GrappleSystem.HeldPinLocal));
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(grapple.Choose(held, 0, held.Location));
        Assert.False(held.Locals.Objects.ContainsKey(GrappleSystem.HeldPinLocal));
    }

    [DataFact]
    public void ADisarmedCharactersWeaponFallsAtOnceUnderEitherRules()
    {
        var f = FlatArea();
        var pc = f.Spawn("pc", 10, 10, Commoner, pc: true);
        var grapple = f.World.System<GrappleSystem>();
        foreach (int classic in new[] { 0, 1 })
        {
            f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = classic;
            var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "t", Tag = "t", Droppable = true };
            f.World.Register(sword); pc.Equipment[EquipSlot.RightHand] = sword; sword.Possessor = pc.Id;
            pc.Locals.Objects[GrappleSystem.DisarmLocal] = sword.Id;
            grapple.Step(1f);
            Assert.False(pc.Locals.Objects.ContainsKey(GrappleSystem.DisarmLocal));
            Assert.Null(pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));
            Assert.Same(pc.Area, sword.Area);                                           // on the ground
        }
    }

    [DataFact]
    public void ANetSlowsAndHampersUntilItsWearerGetsOutAndRootsUnderClassicRules()
    {
        var f = FlatArea();
        var thrower = f.Spawn("thrower", 10, 10, Hostile);
        var target = f.Spawn("target", 12, 10, Commoner);
        int dex = CreatureRules.AbilityScore(f.World, target, NwRules.AbilityDex);
        Assert.True(NetWeapon.Entangle(f.World, thrower, target));
        Assert.False(NetWeapon.Entangle(f.World, thrower, target));                    // already netted
        Assert.Equal(0.5f, CreatureRules.MovementSpeedFactor(f.World, target), 0.01f);
        Assert.Equal(Math.Max(3, dex - 4), CreatureRules.AbilityScore(f.World, target, NwRules.AbilityDex));
        Assert.Contains(target.Effects, e => e.Tag == NetWeapon.Tag && e.Type == NwRules.EffectAttackDecrease && e.Ints[0] == 2);
        target.Abilities[NwRules.AbilityStr] = 18;
        Assert.False(NetWeapon.TryFree(f.World, target, int.MinValue, roll: 20));       // Strength +4: 24 of 25
        target.Abilities[NwRules.AbilityStr] = 20;
        Assert.False(NetWeapon.TryFree(f.World, target, int.MinValue, roll: 19));
        Assert.False(NetWeapon.TryFree(f.World, target, 1, roll: 18));                  // Escape Artist is the better way: 19 of 20
        Assert.True(NetWeapon.TryFree(f.World, target, 1, roll: 19));
        Assert.False(NetWeapon.IsNetted(target));
        Assert.Equal(1f, CreatureRules.MovementSpeedFactor(f.World, target), 0.01f);

        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.True(NetWeapon.Entangle(f.World, thrower, target));
        Assert.Equal(0f, CreatureRules.MovementSpeedFactor(f.World, target));
        Assert.False(NetWeapon.Hampers(f.World, target));
    }

    [DataTheory]
    [InlineData(1, true, true)]
    [InlineData(2, false, false)]
    [InlineData(-1, true, true)]
    [InlineData(-2, false, true)]      // classic rules only mind the larger
    public void ANetOnlyTakesThoseWithinOneSizeOfItsThrower(int larger, bool tabletop, bool classic)
    {
        foreach (bool pnp in new[] { true, false })
        {
            var f = FlatArea();
            f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = pnp ? 0 : 1;
            var thrower = f.Spawn("thrower", 10, 10, Hostile);
            var target = f.Spawn("target", 12, 10, Commoner);
            CreatureRules.CreatureSize(f.World, thrower);      // set from the appearance the first time
            CreatureRules.CreatureSize(f.World, target);
            thrower.Size = 3;
            target.Size = 3 + larger;
            Assert.Equal(pnp ? tabletop : classic, NetWeapon.Entangle(f.World, thrower, target));
        }
    }

    [DataTheory]
    [InlineData(true, true, -100, false)]
    [InlineData(true, true, 100, true)]
    [InlineData(true, false, -100, true)]    // no net
    [InlineData(false, true, -100, false)]   // classic rules: the entangle effect asks for the check
    public void ANettedCasterChecksConcentration(bool tabletop, bool netted, int concentration, bool casts)
    {
        const int wizard = 10, magicMissile = 107;
        var f = FlatArea();
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = tabletop ? 0 : 1;
        var caster = f.Spawn("caster", 10, 10, Hostile);
        var target = f.Spawn("target", 15, 10, Commoner);
        CreatureRules.EnsureInit(f.World, caster);
        var cc = new CreatureClass { Class = wizard, Level = 1 };
        caster.Classes.Add(cc);
        cc.Memorized[1].Add((magicMissile, 0, true));
        caster.Abilities[NwRules.AbilityInt] = 18;
        caster.Skills[SkillIds.Concentration] = concentration;
        caster.Society.Seen.Add(target.Id);
        if (netted) Assert.True(NetWeapon.Entangle(f.World, target, caster));
        var action = new OpenWinter.Game.Spells.CastSpellAction { Spell = magicMissile, Target = target.Id, Class = wizard, MetaMagic = 0 };
        Assert.Equal(ActionStatus.InProgress, action.Step(f.World, caster, 0.1f));
        Assert.True(cc.Memorized[1][0].Ready);
        var after = action.Step(f.World, caster, 2f);
        Assert.Equal(casts, after != ActionStatus.Failed);
        Assert.False(cc.Memorized[1][0].Ready);          // a failed check loses the spell
    }

    [DataFact]
    public void ASprintLetsOneChargeCoverTenTimesTheSpeedOnceAnHour()                        // 接口 343
    {
        var f = FlatArea();
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 0;
        var cat = f.Spawn("cat", 2, 5, Hostile);
        var target = f.Spawn("target", 36, 5, Commoner);                                       // 34 m: past twice a 30 ft speed, within ten times
        var combat = f.World.System<OpenWinter.Game.Combat.CombatSystem>();
        string far = "Your target is too far away to charge.";
        Assert.Equal(far, combat.ChargeHindrance(cat, target));
        cat.Locals.Ints[OpenWinter.Game.Combat.CombatSystem.SprintLocal] = 10;
        Assert.NotEqual(far, combat.ChargeHindrance(cat, target));
        combat.BeginCharge(cat, target);                                                       // spends it
        Assert.True(cat.Locals.Ints.ContainsKey(OpenWinter.Game.Combat.CombatSystem.SprintAtLocal));
        Assert.Equal(10f, OpenWinter.Game.Rules.CreatureRules.MovementRateFactor(f.World, cat), 1);                          // the run-up itself goes ten times as fast
        Assert.Equal(far, combat.ChargeHindrance(cat, target));
        cat.Locals.Ints[OpenWinter.Game.Combat.CombatSystem.SprintAtLocal] -= 3600;            // an hour later
        Assert.NotEqual(far, combat.ChargeHindrance(cat, target));
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;                      // classic rules: no Sprint
        cat.Locals.Ints.Remove(OpenWinter.Game.Combat.CombatSystem.SprintAtLocal);
        Assert.Equal(far, combat.ChargeHindrance(cat, target));
    }

    [DataFact]
    public void ACreaturesOwnRunFeatAndEnduranceCountForRunning()                            // 接口 344
    {
        var f = FlatArea();
        var bear = f.Spawn("bear", 5, 5, Hostile);
        int run = ForkFeatGifts.Run(f.World, bear), check = ForkFeatGifts.RunCheck(f.World, bear);
        bear.Locals.Ints[ForkFeatGifts.RunFeatLocal] = 1;
        bear.Locals.Ints[ForkFeatGifts.RunCheckLocal] = 4;
        Assert.Equal(run + 1, ForkFeatGifts.Run(f.World, bear));
        Assert.Equal(check + 4, ForkFeatGifts.RunCheck(f.World, bear));
        Assert.False(ForkRun.LosesDex(f.World, bear));
    }

    [DataFact]
    public void ANettedCreatureCannotCharge()
    {
        var f = FlatArea();
        var charger = f.Spawn("charger", 10, 10, Hostile);
        var target = f.Spawn("target", 15, 10, Commoner);
        var moves = f.World.System<OpenWinter.Game.Combat.CombatSystem>();
        string caught = "You can't charge while caught in a net.";
        Assert.NotEqual(caught, moves.ChargeHindrance(charger, target));
        Assert.True(NetWeapon.Entangle(f.World, target, charger));
        Assert.True(NetWeapon.Hampers(f.World, charger));
        Assert.Equal(caught, moves.ChargeHindrance(charger, target));
    }

    [Theory]
    [InlineData(10, 0, 0)]
    [InlineData(9, 0, 1)]
    [InlineData(6, 0, 1)]     // short by 4: no headway
    [InlineData(5, 0, 2)]     // short by 5: under the water
    [InlineData(1, 4, 2)]
    [InlineData(2, 8, 0)]
    public void ASwimCheckPassesStrugglesOrGoesUnder(int roll, int bonus, int outcome) => Assert.Equal(outcome, CreatureRules.SwimOutcome(roll, bonus));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 3)]
    [InlineData(2, 6)]
    public void AHeavyLoadCostsThreeOrSixOffTheSwimCheck(int stage, int penalty) => Assert.Equal(penalty, CreatureRules.LoadCheckPenalty(new Creature { LoadStage = stage }));

    [DataFact]
    public void GoingUnderHoldsTheBreathForTwiceConstitutionRoundsThenDrownsInThreeStepsAndAPassBringsTheSwimmerUp()
    {
        var f = PoolArea();
        var player = f.Spawn("player", 5, 5, Commoner, pc: true);
        player.Position = new Vector3(5, 5, 0);
        player.Abilities[NwRules.AbilityCon] = 10;
        player.MaxHitPoints = player.CurrentHitPoints = 30;
        var swimming = f.World.System<SwimmingSystem>();
        var ints = player.Locals.Ints;
        swimming.Round(player, 1, 20);                                   // short by 9: under the water
        Assert.Equal(1, ints[CreatureRules.LocalUnderwater]);
        for (int i = 2; i <= 20; i++) swimming.Round(player, 1, 1);      // the breath holds for 20 rounds
        Assert.Equal(30, HitPoints.Current(player));
        Assert.Equal(0, ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.Round(player, 1, 20);                                   // round 21: a Constitution check, DC 10, passed by a 20
        Assert.Equal(0, ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        swimming.Round(player, 1, 1);                                    // round 22: DC 11, failed
        Assert.Equal(1, ints[CreatureRules.LocalDrowning]);
        Assert.Equal(0, HitPoints.Current(player));
        swimming.Round(player, 1, 1);
        Assert.Equal(-1, HitPoints.Current(player));
        swimming.Round(player, 1, 1);
        Assert.True(player.IsDead);

        // A pass brings a swimmer up and clears the count.
        var other = f.Spawn("other", 5, 6, Commoner, pc: true);
        other.Position = new Vector3(5, 6, 0);
        swimming.Round(other, 1, 20);
        Assert.Equal(1, other.Locals.Ints[CreatureRules.LocalUnderwater]);
        swimming.Round(other, 20, 20);
        Assert.Equal(0, other.Locals.Ints[CreatureRules.LocalUnderwater]);
        Assert.Equal(0, other.Locals.Ints[CreatureRules.LocalBreath]);
    }

    [DataFact]
    public void AWaterBreatherNeverGoesUnder()
    {
        var f = PoolArea();
        var player = f.Spawn("gill", 5, 5, Commoner, pc: true);
        player.Position = new Vector3(5, 5, 0);
        player.Feats.Add(CreatureRules.WaterBreathingFeat);
        f.World.System<SwimmingSystem>().Round(player, 1, 1);
        Assert.Equal(0, player.Locals.Ints.GetValueOrDefault(CreatureRules.LocalUnderwater));
        Assert.Equal(0, player.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDrowning));
    }

    /// <summary>Request 201: the Water Breathing spell (its effects carry the spell's row) is breathing water; when it ends the breath starts over.</summary>
    [DataFact]
    public void TheWaterBreathingSpellHoldsOffTheDrowningAndTheBreathStartsOverWhenItEnds()
    {
        var f = PoolArea();
        var player = f.Spawn("diver", 5, 5, Commoner, pc: true);
        player.Position = new Vector3(5, 5, 0);
        player.Abilities[NwRules.AbilityCon] = 10;
        var swimming = f.World.System<SwimmingSystem>();
        var effects = f.World.System<EffectSystem>();
        var k = EffectConstants.Of(f.World);
        var ints = player.Locals.Ints;
        swimming.Round(player, 1, 20);                                   // under the water
        for (int i = 0; i < 10; i++) swimming.Round(player, 1, 1);
        Assert.Equal(11, ints[CreatureRules.LocalBreath]);
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_SPELL_IMMUNITY"], Ints = { [0] = 3182 }, SpellId = CreatureRules.WaterBreathingSpell }, k.Temporary, player, 600);
        Assert.True(CreatureRules.BreathesWater(f.World, player));
        for (int i = 0; i < 40; i++) swimming.Round(player, 1, 1);       // far past twice Constitution
        Assert.Equal(0, ints.GetValueOrDefault(CreatureRules.LocalDrowning));
        Assert.Equal(0, ints[CreatureRules.LocalBreath]);
        Assert.Equal(1, effects.RemoveWhere(player, e => e.SpellId == CreatureRules.WaterBreathingSpell));
        Assert.False(CreatureRules.BreathesWater(f.World, player));
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_SPELL_IMMUNITY"], Ints = { [0] = 3182 }, SpellId = 18072 }, k.Temporary, player, 600);   // Swimming the Styx (request 203)
        Assert.True(CreatureRules.BreathesWater(f.World, player));
        Assert.Equal(1, effects.RemoveWhere(player, e => e.SpellId == 18072));
        swimming.Round(player, 1, 1);                                    // still under: the count starts at one
        Assert.Equal(1, ints[CreatureRules.LocalBreath]);
    }

    /// <summary>Breathing water from an item (DMG ch. 7): a row of fork_waterbreath.2da with an Item, in the slot it names, carried when Pack is 1, and not once switched off.</summary>
    [DataFact]
    public void AnItemOfTheWaterBreathTableLetsTheWearerBreatheWaterAndNeedNoAirIfItSaysSo()
    {
        var f = PoolArea();
        var player = f.Spawn("diver", 5, 5, Commoner, pc: true);
        var w = f.World;
        var table = new MemorySource("fork_waterbreath");
        table.Set(ResKey.Of("fork_waterbreath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Spell Item Slot Pack Air\r\n0  **** helm_deep 0 0 0\r\n1  **** necklace_adapt **** 0 1\r\n2  **** pearl **** 1 0\r\n"));
        w.Resources.AddFirst(table); w.Resources.ClearCaches();
        Item Make(string tag) { var i = new Item { Tag = tag, ResRef = tag }; w.Register(i); return i; }

        Assert.False(CreatureRules.BreathesWater(w, player));
        var helm = Make("helm_deep");
        player.Equipment[EquipSlot.Neck] = helm;                                          // the wrong slot: the helm goes on the head (slot 0)
        Assert.False(CreatureRules.BreathesWater(w, player));
        player.Equipment.Remove(EquipSlot.Neck);
        player.Equipment[EquipSlot.Head] = helm;
        Assert.True(CreatureRules.BreathesWater(w, player));
        Assert.True(CreatureRules.NeedsBreath(w, player));                                // water only: it still breathes air
        helm.Locals.Ints["OW_WB_OFF"] = 1;                                                // the command word switched it off
        Assert.False(CreatureRules.BreathesWater(w, player));

        var pearl = Make("PEARL");
        player.Inventory.Add(pearl);                                                      // Pack 1: carrying it is enough, whatever the case of the tag
        Assert.True(CreatureRules.BreathesWater(w, player));
        player.Inventory.Remove(pearl);
        Assert.False(CreatureRules.BreathesWater(w, player));
        var necklace = Make("necklace_adapt");
        player.Inventory.Add(necklace);                                                   // a necklace in the pack does nothing
        Assert.False(CreatureRules.BreathesWater(w, player));
        player.Inventory.Remove(necklace);
        player.Equipment[EquipSlot.Neck] = necklace;
        Assert.True(CreatureRules.BreathesWater(w, player));
        Assert.False(CreatureRules.NeedsBreath(w, player));                               // Air 1: no air needed, in a vacuum too
        player.Equipment.Remove(EquipSlot.Neck);
        Assert.True(CreatureRules.NeedsBreath(w, player));
    }

    [Theory]
    [InlineData(9, 1, true)]
    [InlineData(9, 0, false)]
    [InlineData(10, 0, true)]
    [InlineData(1, 8, false)]
    [InlineData(2, 8, true)]
    public void TheSwimCheckIsAgainstTen(int roll, int bonus, bool passes) => Assert.Equal(passes, CreatureRules.SwimPasses(roll, bonus));

    void AssertNoScriptErrors(Fixture f) =>
        Assert.DoesNotContain(f.Log, l => l.Contains("not implemented") || l.Contains("[script") || l.Contains("error", StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ open lock

    [DataFact]
    public void OpenLockOnModuleDoorRollsInCombatAndTakesTwentyOutOfIt()
    {
        var f = ModuleArea("ss_town");
        var door = f.Area.ObjectsOf<Door>().First(d => !d.IsTransition);
        door.Locked = true;
        door.OpenLockDC = 25;
        door.KeyRequired = 0;
        door.Scripts["OnUnlock"] = "skill_unlock";
        var facing = new Vector2(-MathF.Sin(door.Facing), MathF.Cos(door.Facing));
        var thief = f.Spawn("thief", door.Position.X + facing.X * 1.2f, door.Position.Y + facing.Y * 1.2f, pc: true);
        thief.Abilities[1] = 14; // DEX +2
        thief.Skills[SkillIds.OpenLock] = 5;
        Assert.Equal(7, f.Skills.Rank(thief, SkillIds.OpenLock));

        // In combat the d20 is rolled: 10 + 7 = 17 fails DC 25.
        thief.InCombat = true;
        f.Rolls.Enqueue(10);
        f.UseSkill(thief, SkillIds.OpenLock, door);
        Assert.Equal(SkillIds.ActionOpenLock, thief.Locals.Ints["action"]);
        Assert.True(door.Locked);
        Assert.False(f.M.Ints.ContainsKey("unlock_events"));
        var check = f.Output.Notes.Last(n => n.Kind == "skill-check");
        Assert.Contains("\"success\":false", System.Text.Json.JsonSerializer.Serialize(check.Data));

        // 18 + 7 = 25 succeeds; OnUnlock runs with GetLastUnlocked() = the thief.
        f.Rolls.Enqueue(18);
        f.UseSkill(thief, SkillIds.OpenLock, door);
        Assert.False(door.Locked);
        f.Tick(0.2f);
        Assert.Equal(1, f.M.Ints["unlock_events"]);
        Assert.Equal(thief.Id, f.M.Objects["unlocked_by"]);

        // Out of combat the check takes 20 (20 + 7 = 27), no matter the dice; thieves' tools add their bonus and are used up.
        door.Locked = true;
        thief.InCombat = false;
        var tools = f.Give(thief, "nw_it_picks001");
        int toolBonus = f.Skills.ToolBonus(tools, SkillIds.IpThievesTools);
        Assert.True(toolBonus > 0);
        door.OpenLockDC = 27 + toolBonus; // only reachable with the tools
        f.Rolls.Enqueue(1);
        f.UseSkill(thief, SkillIds.OpenLock, door, item: tools);
        Assert.False(door.Locked);
        Assert.Contains(f.Output.Messages, m => m.Pc == thief && m.Text.Contains("Take 20"));
        Assert.True(tools.IsDestroyed || tools.StackSize == 0);
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void KeyRequiredLocksCannotBePicked()
    {
        var f = FlatArea();
        var chest = new Placeable { Tag = "chest", Useable = true, HasInventory = true, Locked = true, KeyRequired = 1, KeyName = "chest_key", OpenLockDC = 1 };
        f.World.AddToArea(chest, f.Area, new Vector3(10, 10, 0), 0);
        var thief = f.Spawn("thief", 11, 10);
        thief.Skills[SkillIds.OpenLock] = 40;
        f.UseSkill(thief, SkillIds.OpenLock, chest);
        Assert.True(chest.Locked);
        Assert.DoesNotContain(f.Output.Notes, n => n.Kind == "skill-check");
    }

    // ------------------------------------------------------------------ traps

    [DataFact]
    public void TrapIsFoundBySearchThenDisarmed()
    {
        var f = FlatArea();
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "SKILL_TRAP", 1, "skill_disarm", "")!;
        var rogue = f.Spawn("rogue", 23, 20, pc: true);
        rogue.Skills[SkillIds.Search] = 4;
        rogue.Skills[SkillIds.DisableTrap] = 6;
        rogue.Abilities[3] = 14; // INT +2
        rogue.Locals.Objects["watch"] = trap.Id;
        int detectDc = ((ITrappable)trap).TrapDetectDCValue;

        // Passive search uses half the skill: 10 + (4 + 2) / 2 = 13 vs the minor spike's detect DC.
        f.Tick(0.2f);
        f.Run("skill_status", rogue);
        Assert.True(detectDc <= 13);
        Assert.Equal(1, rogue.Locals.Ints["trap_detected"]);
        Assert.Contains(f.Output.Notes, n => n.Kind == "trap-detected" && n.Player == rogue);

        // Examine opens the trap's examine window with a difficulty; disarming out of combat takes 20: 20 + 8 vs DC 22,
        // 4.5 s at the trap.
        f.UseSkill(rogue, SkillIds.DisableTrap, trap, SkillIds.SubSkillExamineTrap);
        Assert.Contains(f.Output.Notes, n => n.Kind == "examine" && n.Player == rogue && n.Subject == trap.Id);
        Assert.Contains(f.Output.Messages, m => m.Text.StartsWith("Take 20 : rogue : Examine Trap : *success*"));
        f.UseSkill(rogue, SkillIds.DisableTrap, trap);
        f.Tick(0.2f);
        Assert.Equal(1, f.M.Ints["disarm_events"]);
        Assert.Equal(rogue.Id, f.M.Objects["disarmed_by"]);
        Assert.True(trap.IsDestroyed); // trap triggers go away once disarmed
        Assert.Contains(f.Output.Messages, m => m.Pc == rogue && m.Text.Contains("*success*") && m.Text.Contains("vs. DC: 22"));
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void NpcsSearchByDetectModeAndTheTrapFactionsReputation()
    {
        // As measured (trap_rules_npc): passive within 3.33 m every 6 s with a d10, detect mode within 6.66 m
        // every 3 s with a d20; standing still is not detect mode; a trap whose faction likes the searcher is never found.
        var f = FlatArea();
        const int Merchant = 3;
        f.World.Factions.SetFactionReputation(Merchant, Hostile, 100);
        TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(10, 10, 0), 0), 1f, "T_NEAR", Commoner, "", "");
        TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(25, 10, 0), 0), 1f, "T_FAR", Commoner, "", "");
        TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(10, 30, 0), 0), 1f, "T_MODE", Commoner, "", "");
        var friend = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(30, 30, 0), 0), 1f, "T_FRIEND", Merchant, "", "")!;
        foreach (var t in f.Area.Objects.OfType<Trigger>()) ((ITrappable)t).TrapDetectDCValue = 1;
        var near = f.Spawn("near", 10, 14, Hostile);   // 3 m from the edge
        var far = f.Spawn("far", 25, 16, Hostile);     // 5 m
        var mode = f.Spawn("mode", 10, 36, Hostile);   // 5 m, in detect mode
        mode.DetectMode = true;
        var liked = f.Spawn("liked", 30, 33, Hostile);
        f.Tick(7f);
        bool Found(string tag, Creature c) => ((ITrappable)f.Area.Objects.First(o => o.Tag == tag)).Trap.DetectedBy.Contains(c.Id);
        Assert.True(Found("T_NEAR", near));
        Assert.False(Found("T_FAR", far));
        Assert.True(Found("T_MODE", mode));
        Assert.DoesNotContain(liked.Id, ((ITrappable)friend).Trap.DetectedBy);
    }

    [DataFact]
    public void NpcTrapsGoOffForNpcsTheirSetterDislikes()
    {
        var f = FlatArea();
        const int Defender = 4;
        // The walker's view of the setter (else the trap's faction) counts, not the other way round (nwserver trap_trigger
        // with Prelude's factions): Hostile dislikes Defender, Commoner likes it though Defender dislikes Commoner.
        f.World.Factions.SetFactionReputation(Hostile, Defender, 0);
        f.World.Factions.SetFactionReputation(Defender, Hostile, 100);
        f.World.Factions.SetFactionReputation(Commoner, Defender, 100);
        f.World.Factions.SetFactionReputation(Defender, Commoner, 0);
        var setter = f.Spawn("setter", 2, 2, Defender);
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "KIT", Defender, "", "", setter.Id)!;
        var data = ((ITrappable)trap).Trap;
        Assert.True(TrapSystem.NpcClash(f.World, data, f.Spawn("hostile", 30, 30, Hostile)));
        Assert.False(TrapSystem.NpcClash(f.World, data, f.Spawn("commoner", 32, 30, Commoner)));
        Assert.False(TrapSystem.NpcClash(f.World, data, f.Spawn("defender", 34, 30, Defender)));
        // The setter joins the hostiles: its own reputation counts while it exists.
        setter.Faction = Hostile;
        Assert.False(TrapSystem.NpcClash(f.World, data, f.Spawn("hostile2", 36, 30, Hostile)));
    }

    [DataFact]
    public void TrapsNeverGoOffOnPlotCreatures()
    {
        var f = FlatArea();
        const int Defender = 4;
        f.World.Factions.SetFactionReputation(Hostile, Defender, 0);
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "PLOT", Defender, "", "")!;
        var walker = f.Spawn("hostile", 30, 30, Hostile);
        Assert.True(TrapSystem.SpringsFor(f.World, trap, walker));
        // nwserver trap_crit_ctl: plot walkers 0 of 4, plot disarmers 0 of 12.
        walker.Plot = true;
        Assert.False(TrapSystem.SpringsFor(f.World, trap, walker));
        Assert.False(TrapSystem.NpcCriticalClash(f.World, trap, walker));
    }

    [DataFact]
    public void ATrappedPlaceablesOwnFactionDecidesACriticalFailure()
    {
        var f = FlatArea();
        const int Defender = 4;
        f.World.Factions.SetFactionReputation(Hostile, Commoner, 0);
        f.World.Factions.SetFactionReputation(Hostile, Hostile, 100);
        var chest = new Placeable { Tag = "CHEST" };
        f.World.AddToArea(chest, f.Area, new Vector3(20, 20, 0), 0);
        f.World.Factions.SetObjectFaction(chest, Hostile);
        TrapSystem.Arm(f.World, chest, 0, Defender, "", "");
        // nwserver trap_crit_ctl: a Hostile chest's trap went off on Commoner disarmers, never on Hostile ones whatever
        // faction the trap was given.
        Assert.True(TrapSystem.NpcCriticalClash(f.World, chest, f.Spawn("commoner", 22, 20, Commoner)));
        Assert.False(TrapSystem.NpcCriticalClash(f.World, chest, f.Spawn("hostile", 18, 20, Hostile)));
    }

    [DataFact]
    public void ATrapsCreatorAlwaysDisarmsIt()
    {
        var f = FlatArea();
        var setter = f.Spawn("setter", 23, 20);
        setter.Skills[SkillIds.DisableTrap] = 1;
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "OWN", Commoner, "", "", setter.Id)!;
        ((ITrappable)trap).TrapDisarmDCValue = 120;
        f.UseSkill(setter, SkillIds.DisableTrap, trap);
        f.Tick(0.2f);
        Assert.False(((ITrappable)trap).IsTrapped);
    }

    [DataFact]
    public void BotchedDisarmSetsTheTrapOffAndRecoverGivesTheKit()
    {
        var f = FlatArea();
        var loc = new Location(f.Area.Id, new Vector3(20, 20, 0), 0);
        var deadly = TrapSystem.CreateAt(f.World, 3, loc, 2f, "DEADLY", 1, "", "")!; // DC 36: rogues only
        var clumsy = f.Spawn("clumsy", 25, 20, pc: true);
        clumsy.Skills[SkillIds.DisableTrap] = 1; // needs training
        clumsy.IsImmortal = true;
        f.UseSkill(clumsy, SkillIds.DisableTrap, deadly);
        Assert.True(((ITrappable)deadly).IsTrapped); // a non-rogue can't disarm above DC 35
        // Taking 20 out of combat, a miss is "success not possible" and never sets the trap off (traprules C_FAIL).
        Assert.Contains(f.Output.Messages, m => m.Pc == clumsy && m.Text.Contains("*success not possible*"));
        f.Rolls.Clear();
        clumsy.InCombat = true; // no taking 20

        var minor = TrapSystem.CreateAt(f.World, 0, loc with { Position = new Vector3(30, 30, 0) }, 2f, "MINOR", 1, "", "")!;
        f.Rolls.Enqueue(1); // 1 + 1 vs 22: a critical failure
        f.UseSkill(clumsy, SkillIds.DisableTrap, minor);
        Assert.Contains(f.Output.Notes, n => n.Kind == "trap-triggered" && n.Subject == minor.Id);
        Assert.Contains(f.Output.Messages, m => m.Pc == clumsy && m.Text.Contains("*critical failure*"));
        Assert.Contains(f.Output.Messages, m => m.Pc == clumsy && m.Text == TrapSystem.TriggeredMessage);

        var rogue = f.Spawn("rogue", 31, 10, pc: true);
        rogue.Classes.Add(new CreatureClass { Class = SkillIds.ClassRogue, Level = 10 });
        rogue.Skills[SkillIds.DisableTrap] = 30;
        var spike = TrapSystem.CreateAt(f.World, 0, loc with { Position = new Vector3(40, 10, 0) }, 2f, "SPIKE", 1, "", "")!;
        f.UseSkill(rogue, SkillIds.DisableTrap, spike, SkillIds.SubSkillRecoverTrap);
        f.Tick(0.1f); // a trap trigger goes a moment after its OnDisarm
        Assert.False(((ITrappable)spike).IsTrapped);
        Assert.True(spike.IsDestroyed);
        Assert.Contains(rogue.Inventory, i => i.Tag.Equals("NW_IT_TRAP001", StringComparison.OrdinalIgnoreCase));
    }

    [DataFact]
    public void TrapKitSetsATrapThePartySees()
    {
        var f = FlatArea();
        var setter = f.Spawn("setter", 15, 15, pc: true);
        setter.Skills[SkillIds.SetTrap] = 10;
        var kit = f.Give(setter, "nw_it_trap001");
        Assert.Equal(0, f.Skills.TrapKitType(kit)); // minor spike
        // ActionUseSkill(SKILL_SET_TRAP) does nothing; the kit is used at a spot (trap_set).
        f.UseSkill(setter, SkillIds.SetTrap, null, item: kit);
        Assert.Empty(f.Area.ObjectsOf<Trigger>().Where(t => t.TriggerType == Trigger.TypeTrap));
        setter.Actions.Add(new UseItemAction { ItemId = kit.Id, Property = kit.Properties[0], TargetLocation = new Location(f.Area.Id, new Vector3(18, 15, 0), 30) });
        for (int i = 0; i < 100 && setter.Actions.Count > 0; i++) f.World.Step(0.1f);
        var trap = f.Area.ObjectsOf<Trigger>().Single(t => t.TriggerType == Trigger.TypeTrap);
        var t = (ITrappable)trap;
        Assert.True(t.IsTrapped);
        Assert.Equal(setter.Id, t.Trap.Creator);
        // Seen by the setter's party, though not "detected" by it.
        Assert.DoesNotContain(setter.Id, t.Trap.DetectedBy);
        Assert.True(TrapSystem.Shows(f.World, trap, setter));
        Assert.Contains(f.Output.Notes, n => n.Kind == "trap-detected" && n.Player == setter && n.Subject == trap.Id);
        Assert.True(kit.IsDestroyed);
        // DCs: DetectDCMod 10 / DisarmDCMod 22 plus the Set Trap bonus (10 ranks), no roll; a 4 m square at the spot.
        Assert.Equal(20, t.TrapDetectDCValue);
        Assert.Equal(32, t.TrapDisarmDCValue);
        Assert.Equal(new Vector3(18, 15, 0), trap.Position with { Z = 0 });
        Assert.Equal(4f, trap.Geometry.Max(p => p.X) - trap.Geometry.Min(p => p.X), 3);
        Assert.Contains(f.Output.Messages, m => m.Text.StartsWith("Take 20 : setter : Set Trap : *success*"));
    }

    /// <summary>A walker crossing a 2 m trap at (x, 20) from 3 m west to 3 m east.</summary>
    static void Cross(Fixture f, Creature c, float x)
    {
        f.World.Jump(c, new Location(f.Area.Id, new Vector3(x - 3, 20, 0), 0));
        c.Actions.Add(new MoveAction { Target = new Vector3(x + 3, 20, 0) });
        for (int i = 0; i < 80 && c.Actions.Count > 0; i++) f.World.Step(0.1f);
    }

    [DataFact]
    public void TrapTriggersGoOffOnlyBetweenThePlayersSideAndItsEnemies()
    {
        var f = FlatArea();
        Trigger Trap(float x, int faction)
        {
            var t = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(x, 20, 0), 0), 1f, "T" + x, faction, "", "world_evt")!;
            t.Scripts["ScriptOnEnter"] = "world_evt";
            return t;
        }
        var pc = f.Spawn("pc", 2, 2, pc: true);
        pc.IsImmortal = true;
        int party = f.World.Factions.FactionOf(pc)!.Value;

        // Between NPCs a trap notices a creature its faction dislikes (trap_rules_npc, with a faction table): a commoner
        // walks across a merchant trap (merchants like commoners) without OnEnter, and sets off a hostile one.
        const int Merchant = 3;
        f.World.Factions.SetFactionReputation(Merchant, Commoner, 100);
        var merchantTrap = Trap(5, Merchant);
        var commoner = f.Spawn("commoner", 2, 6);
        Cross(f, commoner, 5);
        Assert.True(((ITrappable)merchantTrap).IsTrapped);
        Assert.False(merchantTrap.Locals.Ints.ContainsKey("events"));
        var npcTrap = Trap(15, Hostile);
        Cross(f, commoner, 15);
        Assert.True(npcTrap.IsDestroyed);
        Assert.Equal(commoner.Id, npcTrap.Locals.Objects["entering"]);
        var hostileTrap = Trap(10, Hostile);

        // The player sets it off: the trap's script and OnEnter, then a one-shot trap trigger is gone (traprules WALK).
        Cross(f, pc, 10);
        Assert.Equal(2, hostileTrap.Locals.Ints["events"]);
        Assert.Equal(pc.Id, hostileTrap.Locals.Objects["entering"]);
        Assert.True(hostileTrap.IsDestroyed);
        Assert.Contains(f.Output.Messages, m => m.Pc == pc && m.Text == TrapSystem.TriggeredMessage);

        // Not a commoner trap (traplook COMMONER_TRAP).
        var commonerTrap = Trap(20, Commoner);
        Cross(f, pc, 20);
        Assert.True(((ITrappable)commonerTrap).IsTrapped);

        // The players' trap: a hostile creature sets it off, a commoner doesn't (traprules SET, traplook).
        var partyTrap = Trap(30, party);
        Cross(f, commoner, 30);
        Assert.True(((ITrappable)partyTrap).IsTrapped);
        var hostile = f.Spawn("hostile", 2, 10, Hostile);
        Cross(f, hostile, 30);
        Assert.True(partyTrap.IsDestroyed);
        Assert.Equal(hostile.Id, partyTrap.Locals.Objects["entering"]);

        // A henchman is on the player's side (traprules HWALK).
        var hench = f.Spawn("hench", 2, 14);
        hench.Master = pc.Id;
        var trap2 = Trap(40, Hostile);
        Cross(f, hench, 40);
        Assert.True(trap2.IsDestroyed);
        Assert.Equal(hench.Id, trap2.Locals.Objects["entering"]);
        Assert.DoesNotContain(f.Output.Messages, m => m.Text == TrapSystem.TriggeredMessage && m.Pc != pc);
    }

    [DataFact]
    public void NpcsSearchForThemselvesAndThePartyShares()
    {
        var f = FlatArea();
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 1f, "T", Hostile, "", "")!;
        ((ITrappable)trap).TrapDetectDCValue = 1;
        // An NPC finds a trap of a faction that dislikes it, for itself only (trap_rules_npc).
        var npc = f.Spawn("npc", 23, 20);
        npc.Skills[SkillIds.Search] = 20;
        f.Tick(7f);
        Assert.Equal(new[] { npc.Id }, ((ITrappable)trap).Trap.DetectedBy);

        // The henchman beside the trap finds it; its player 8 m away learns it too. GetLastTrapDetected doesn't change
        // (the original's stayed invalid after a find).
        var pc = f.Spawn("pc", 29, 20, pc: true);
        var hench = f.Spawn("hench", 22.5f, 20);
        hench.Master = pc.Id;
        hench.Skills[SkillIds.Search] = 20;
        f.Tick(0.3f);
        var t = ((ITrappable)trap).Trap;
        Assert.Contains(hench.Id, t.DetectedBy);
        Assert.Contains(pc.Id, t.DetectedBy);
        Assert.Equal(GameObject.InvalidId, hench.LastTrapDetected);
        Assert.Contains(f.Output.Notes, n => n.Kind == "trap-detected" && n.Player == pc && n.Subject == trap.Id);
    }

    [DataFact]
    public void DisableTrapKneelsThenResolvesAndOnlyRoguesDisarmAboveDc35()
    {
        var f = FlatArea();
        var chest = new Placeable { Tag = "CHEST", HasInventory = true, Name = new LocString("Chest") };
        f.World.AddToArea(chest, f.Area, new Vector3(20, 20, 0), 0);
        TrapSystem.Arm(f.World, chest, 0, Hostile, "skill_disarm", "");
        ((ITrappable)chest).TrapDisarmDCValue = 36;
        var fighter = f.Spawn("fighter", 21, 20, pc: true); // already within reach
        fighter.Skills[SkillIds.DisableTrap] = 60;
        fighter.Locals.Ints["skill"] = SkillIds.DisableTrap;
        fighter.Actions.Add(new UseSkillAction { Skill = SkillIds.DisableTrap, Target = chest.Id, Range = 2f });
        f.Tick(4.2f);
        Assert.Equal(SkillIds.ActionDisableTrap, fighter.Actions[0].ActionType); // still kneeling
        f.Tick(0.6f);
        Assert.Empty(fighter.Actions);
        Assert.True(((ITrappable)chest).IsTrapped); // DC 36: rogues only (trap_disarm ROGUE36)

        // Recovering isn't rogue-only (ROGUEREC36), and gives the kit; nobody has detected the trap afterwards.
        TrapSystem.SetDetected(f.World, chest, fighter, true);
        fighter.Actions.Add(new UseSkillAction { Skill = SkillIds.DisableTrap, SubSkill = SkillIds.SubSkillRecoverTrap, Target = chest.Id, Range = 2f });
        f.Tick(5f);
        Assert.False(((ITrappable)chest).IsTrapped);
        Assert.Empty(((ITrappable)chest).Trap.DetectedBy);
        Assert.Contains(fighter.Inventory, i => i.Tag.Equals("NW_IT_TRAP001", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(fighter.Id, f.M.Objects["disarmed_by"]);
    }

    [DataFact]
    public void FlaggedTrapsShowToEveryoneWithoutBeingDetected()
    {
        var f = FlatArea();
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 1f, "T", Hostile, "", "")!;
        ((ITrappable)trap).TrapDetectDCValue = 250;
        var flagger = f.Spawn("flagger", 23, 20, pc: true);
        flagger.Skills[SkillIds.DisableTrap] = 10;
        var other = f.Spawn("other", 30, 30, pc: true);
        f.UseSkill(flagger, SkillIds.DisableTrap, trap, SkillIds.SubSkillFlagTrap);
        var t = (ITrappable)trap;
        Assert.True(t.Trap.Flagged);
        Assert.DoesNotContain(other.Id, t.Trap.DetectedBy); // trap_disarm FLAG: detected.other 0
        Assert.True(TrapSystem.Shows(f.World, trap, other));
        Assert.Contains(f.Output.Notes, n => n.Kind == "trap-detected" && n.Player == other && n.Subject == trap.Id);
    }

    // ------------------------------------------------------------------ pick pocket

    [DataFact]
    public void PickPocketStealsUnnoticedOrAngersTheVictim()
    {
        var f = FlatArea();
        var thief = f.Spawn("thief", 10, 10, pc: true);
        thief.Skills[SkillIds.PickPocket] = 10;
        var mark = f.Spawn("mark", 11, 10);
        mark.Scripts["ScriptDisturbed"] = "skill_dist";
        var purse = f.Give(mark, "nw_it_gem001");
        purse.Pickpocketable = true;

        // Theft: 15 + 10 beats DC 20; the mark's Spot roll of 2 doesn't beat 25.
        f.Rolls.Enqueue(15); f.Rolls.Enqueue(2); f.Rolls.Enqueue(1);
        f.UseSkill(thief, SkillIds.PickPocket, mark);
        Assert.Equal(thief, f.World.Inventory.Owner(purse) ?? f.World.Inventory.Owner(thief.Inventory.First()));
        Assert.Contains(thief.Inventory, i => i.Stolen);
        f.Tick(0.2f);
        Assert.False(mark.Locals.Ints.ContainsKey("disturb_events"));
        Assert.False(f.World.Factions.IsEnemyOf(mark, thief));

        // Botched and seen: the mark turns hostile and its OnDisturbed runs with INVENTORY_DISTURB_TYPE_STOLEN.
        var ring = f.Give(mark, "nw_it_gem001");
        ring.Pickpocketable = true;
        f.Rolls.Enqueue(1); f.Rolls.Enqueue(20);
        f.UseSkill(thief, SkillIds.PickPocket, mark);
        f.Tick(0.2f);
        Assert.Contains(ring, mark.Inventory);
        Assert.Equal(1, mark.Locals.Ints["disturb_events"]);
        Assert.Equal(thief.Id, mark.Locals.Objects["disturber"]);
        Assert.Equal(SkillIds.DisturbStolen, mark.Locals.Ints["disturb_type"]);
        mark.Locals.Objects["watch"] = thief.Id;
        f.Run("skill_status", mark);
        Assert.Equal(1, mark.Locals.Ints["enemy"]);
        AssertNoScriptErrors(f);
    }

    // ------------------------------------------------------------------ taunt

    [DataFact]
    public void TauntLowersArmourClassAndAddsSpellFailure()
    {
        var f = FlatArea();
        var taunter = f.Spawn("taunter", 10, 10, pc: true);
        taunter.Skills[SkillIds.Taunt] = 10;
        var ogre = f.Spawn("ogre", 11, 10, Hostile);
        f.Run("skill_status", ogre);
        int acBefore = ogre.Locals.Ints["ac"];

        f.Rolls.Enqueue(5); f.Rolls.Enqueue(15); // Concentration 5 + 0 against Taunt 15 + 10: 20 points, capped at 6
        f.UseSkill(taunter, SkillIds.Taunt, ogre);
        Assert.Equal(SkillIds.ActionTaunt, taunter.Locals.Ints["action"]);
        f.Run("skill_status", ogre);
        Assert.Equal(6, ogre.Locals.Ints["ac_decrease"]);
        Assert.Equal(30, ogre.Locals.Ints["spell_failure"]);
        Assert.Equal(acBefore - 6, ogre.Locals.Ints["ac"]);

        // Not cumulative: a second taunt replaces the first.
        f.Rolls.Enqueue(15); f.Rolls.Enqueue(9); // 19 - 15 = 4
        f.UseSkill(taunter, SkillIds.Taunt, ogre);
        f.Run("skill_status", ogre);
        Assert.Equal(4, ogre.Locals.Ints["ac_decrease"]);
        Assert.Equal(2, ogre.Locals.Ints["effects"]);

        // Wears off after TAUNT_EFFECT_DURATION.
        f.Tick(31f);
        f.Run("skill_status", ogre);
        Assert.Equal(0, ogre.Locals.Ints["effects"]);
        AssertNoScriptErrors(f);
    }

    // ------------------------------------------------------------------ heal

    [DataFact]
    public void HealersKitHealsAndCuresPoison()
    {
        var f = FlatArea();
        var medic = f.Spawn("medic", 10, 10, pc: true);
        medic.Skills[SkillIds.Heal] = 5;
        var patient = f.Spawn("patient", 11, 10);
        patient.CurrentHitPoints = 2;
        var k = EffectConstants.Of(f.World);
        var poison = new Effect { Type = SkillIds.EffectPoison, SubType = k.Extraordinary };
        poison.Ints[0] = 0; // Nightshade, DC 10
        f.World.System<EffectSystem>().Apply(poison, k.Permanent, patient, 0);
        var kit = f.Give(medic, "nw_it_medkit001");
        int kitBonus = f.Skills.ToolBonus(kit, SkillIds.IpHealersKit);
        Assert.True(kitBonus > 0);

        f.Rolls.Enqueue(4); // 4 + 5 + kit
        f.UseSkill(medic, SkillIds.Heal, patient, item: kit);
        f.Run("skill_status", patient);
        Assert.Equal(Math.Min(20, 2 + 4 + 5 + kitBonus), patient.Locals.Ints["hp"]);
        Assert.False(patient.Locals.Ints.ContainsKey("poisoned"));
        Assert.True(kit.IsDestroyed || kit.StackSize == 0);

        // Nobody to treat: healthy and unpoisoned.
        patient.CurrentHitPoints = 20;
        Assert.False(f.Skills.Heal(medic, patient, null));
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void HealersKitSignalsSpellCastAtOnThePatientEvenAtFullHitPoints()
    {
        // A dying henchman is held at full hit points by the stock KeepDead, so the kit's SpellCastAt(SPELL_HEALINGKIT)
        // must reach the patient before the "nothing to treat" check (x0_ch_hen_spell answers it to raise them).
        var f = FlatArea();
        var medic = f.Spawn("medic", 10, 10, pc: true);
        medic.Skills[SkillIds.Heal] = 5;
        var patient = f.Spawn("patient", 11, 10);
        patient.Scripts["ScriptSpellAt"] = "spells_at";
        var kit = f.Give(medic, "nw_it_medkit001");
        Assert.Equal(20, patient.CurrentHitPoints);
        Assert.Equal(20, patient.MaxHitPoints);

        f.UseSkill(medic, SkillIds.Heal, patient, item: kit);
        f.Tick(0.3f);
        Assert.Equal(1, f.M.Ints["sat_count"]);
        Assert.Equal(506, f.M.Ints["sat_spell"]); // SPELL_HEALINGKIT
        Assert.Equal(medic.Id, f.M.Objects["sat_caster"]);
        Assert.Equal(0, f.M.Ints["sat_harmful"]);
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void ADyingHenchmanIsRaisedByAHealersKitThroughTheStockSpellScript()
    {
        var f = FlatArea();
        var medic = f.Spawn("medic", 10, 10, pc: true);
        medic.Skills[SkillIds.Heal] = 5;
        var hench = f.World.Creatures.FromBlueprint("nw_hen_gal_01")!;
        f.World.AddToArea(hench, f.Area, new Vector3(11, 10, 0), 0);
        AssociateService.Add(f.World, medic, hench, AssociateService.Henchman);
        hench.Scripts["ScriptSpellAt"] = "x0_ch_hen_spell";
        // The stuck state a dying henchman has after PartialRes/KeepDead: full hit points, DYING | BUSY, plot, uncommandable.
        const int Dying = 0x00010000, Busy = 0x40000000;
        hench.Locals.Ints["NW_ASSOCIATE_MASTER"] = Dying | Busy;
        hench.Plot = true;
        hench.Commandable = false;
        hench.CurrentHitPoints = hench.MaxHitPoints;

        var kit = f.Give(medic, "nw_it_medkit001");
        f.UseSkill(medic, SkillIds.Heal, hench, item: kit);
        f.Tick(2.0f);

        int state = hench.Locals.Ints.GetValueOrDefault("NW_ASSOCIATE_MASTER");
        Assert.Equal(0, state & Dying);
        Assert.Equal(0, state & Busy);
        Assert.True(hench.Commandable);
        Assert.False(hench.Plot);
        Assert.Equal(0, hench.Locals.Ints.GetValueOrDefault("X0_L_WAS_HEALED"));
        AssertNoScriptErrors(f);
    }

    // ------------------------------------------------------------------ stealth

    [DataFact]
    public void StealthIsRefusedOnlyToACreatureThatIsAttacking()
    {
        var f = FlatArea();
        var sneak = f.Spawn("sneak", 15, 10, Hostile);
        var victim = f.Spawn("victim", 16.5f, 10, Commoner);
        sneak.Locals.Ints["mode"] = SkillIds.ModeStealth;
        sneak.Locals.Ints["mode_set"] = 1;
        sneak.Locals.Ints["mode_on"] = 1;

        // Being attacked (in combat, not attacking) still allows it (nwserver stealth_modes victim.plain).
        sneak.InCombat = true;
        f.Run("skill_mode", sneak);
        Assert.Equal(1, sneak.Locals.Ints["mode_now"]);
        sneak.Locals.Ints["mode_on"] = 0;
        f.Run("skill_mode", sneak);
        Assert.Equal(0, sneak.Locals.Ints["stealth"]);

        // Attacking refuses it, Hide in Plain Sight or not (fight.plain, fighthips).
        f.World.System<OpenWinter.Game.Combat.CombatSystem>().Attack(sneak, victim);
        sneak.Feats.Add(SkillIds.FeatHideInPlainSight);
        sneak.Locals.Ints["mode_on"] = 1;
        f.Run("skill_mode", sneak);
        Assert.Equal(0, sneak.Locals.Ints["mode_now"]);
        Assert.True(SkillSystem.ForcesWalk(f.World, victim) == false);
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void ASpottedHiderStaysSpottedUntilItGetsOutOfSight()
    {
        var f = FlatArea();
        var watcher = f.Spawn("watcher", 10, 10, Commoner, pc: true);
        var sneak = f.Spawn("sneak", 15, 10, Hostile);
        sneak.Skills[SkillIds.Hide] = 10;
        sneak.Skills[SkillIds.MoveSilently] = 10;
        watcher.Locals.Objects["watch"] = sneak.Id;
        Assert.True(f.Skills.SetActionMode(sneak, SkillIds.ModeStealth, true));

        // Dice of 10 all round against a passive watcher (half its skill): Spot 0 + 10 - 10 - 10 - 5 + 5 = -10,
        // Listen at 5 m one less.
        f.Tick(1f);
        f.Run("skill_mode", watcher);
        Assert.Equal(0, watcher.Locals.Ints["seen"]);
        Assert.Equal(0, watcher.Locals.Ints["heard"]);
        Assert.Contains(f.Output.Notes, n => n.Kind == "stealth-visibility" && n.Player == watcher && n.Subject == sneak.Id);

        // Every pass compares the cached dice, so better eyes help at the next pass: half of 40 makes it +10.
        watcher.Skills[SkillIds.Spot] = 40;
        f.Tick(0.3f);
        f.Run("skill_mode", watcher);
        Assert.Equal(1, watcher.Locals.Ints["seen"]);
        Assert.Equal(0, watcher.Locals.Ints["heard"]);

        // Spotted stays spotted while in view, whatever the skills do now (stealth_rules sticky).
        watcher.Skills[SkillIds.Spot] = 0;
        f.Tick(16f);
        f.Run("skill_mode", watcher);
        Assert.Equal(1, watcher.Locals.Ints["seen"]);

        // Out of sight range and back: hidden again (rehide).
        f.World.Jump(sneak, new Location(f.Area.Id, new Vector3(39, 39, 0), 0));
        f.Tick(1f);
        f.World.Jump(sneak, new Location(f.Area.Id, new Vector3(15, 10, 0), 0));
        f.Tick(1f);
        f.Run("skill_mode", watcher);
        Assert.Equal(0, watcher.Locals.Ints["seen"]);
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void SpotAndListenTotalsFollowTheMeasuredFormula()
    {
        var f = FlatArea();
        var watcher = f.Spawn("watcher", 10, 10, Commoner);
        var sneak = f.Spawn("sneak", 13, 10, Hostile);
        watcher.Skills[SkillIds.Spot] = 9;
        watcher.Skills[SkillIds.Listen] = 9;
        sneak.Skills[SkillIds.Hide] = 3;
        sneak.Skills[SkillIds.MoveSilently] = 3;
        var od = f.Skills.DiceOf(watcher);
        var hd = f.Skills.DiceOf(sneak);
        (od.Spot, od.Listen, hd.Hide, hd.MoveSilently) = (7, 6, 12, 11);

        // Standing in the idle stance (placed in the toolset, or stopped since it was made) it is active: full skill.
        Assert.Equal(1, f.Skills.SpotTotal(watcher, sneak));
        // Made at runtime and never moved (the combat-ready stance): passive (stealth_check_stance).
        watcher.IdleStance = false;
        // Passive: half the skill (9 -> 4) + die 7 - 12 - 3, a still hider -5, a still watcher +5.
        Assert.Equal(-4, f.Skills.SpotTotal(watcher, sneak));
        // Listen also loses a point per whole 3 m: 4 + 6 - 11 - 3 - 1.
        Assert.Equal(-5, f.Skills.ListenTotal(watcher, sneak, 3f));
        // Detect mode: the full skill.
        f.Skills.SetActionMode(watcher, SkillIds.ModeDetect, true);
        Assert.Equal(1, f.Skills.SpotTotal(watcher, sneak));
        Assert.True(f.Skills.SpotSucceeds(watcher, sneak));
        // A moving hider loses its -5, a watcher in combat takes -10.
        sneak.Speed = 1.5f;
        watcher.InCombat = true;
        Assert.Equal(-4, f.Skills.SpotTotal(watcher, sneak));
        sneak.Speed = 0;
        watcher.InCombat = false;
        // A tie goes to the hider; a 20 on its die is no more than its number (stealth_check_stance: 166 of 166 and 154
        // of 154 seen where the numbers can't fail).
        hd.Hide = 13;
        Assert.Equal(0, f.Skills.SpotTotal(watcher, sneak));
        Assert.False(f.Skills.SpotSucceeds(watcher, sneak));
        hd.Hide = 20;
        watcher.Skills[SkillIds.Spot] = 60;
        Assert.True(f.Skills.SpotTotal(watcher, sneak) > 0);
        Assert.True(f.Skills.SpotSucceeds(watcher, sneak));
        // The area's ModSpotCheck adds.
        f.Area.Are.SetInt("ModSpotCheck", -10);
        hd.Hide = 12;
        watcher.Skills[SkillIds.Spot] = 9;
        Assert.Equal(-9, f.Skills.SpotTotal(watcher, sneak));

        // Size: Spot by the difference (two steps or less), Listen by the hider's own size.
        Assert.Equal(new[] { 0, -8, -4, 0, 4, 8, 0 }, new[] { -3, -2, -1, 0, 1, 2, 3 }.Select(SkillSystem.SpotSizeModifier));
        Assert.Equal(new[] { -8, -4, 0, 4, 8 }, new[] { 1, 2, 3, 4, 5 }.Select(SkillSystem.ListenSizeModifier));
    }

    [DataFact]
    public void StealthDiceRefreshAtMostEverySixSecondsInTheCreaturesOwnPass()
    {
        var f = FlatArea();
        var sides = new List<int>();
        f.Skills.StealthDie = s => { sides.Add(s); return 7; };
        var sneak = f.Spawn("sneak", 13, 10, Hostile);
        sneak.IdleStance = false; // made at runtime, never moved: not active (stealth_check_stance)
        var d = f.Skills.DiceOf(sneak);
        // A new creature's dice are 1-10.
        Assert.Equal(new[] { 10, 10, 10, 10 }, sides);
        sides.Clear();
        // The first pass that evaluates someone refreshes them. Not in stealth, not active: new d10 Spot and Listen
        // dice only.
        f.Skills.RefreshDice(sneak);
        Assert.Equal(new[] { 10, 10 }, sides);
        sides.Clear();
        f.Tick(3f); // alone in the area, it evaluates nobody in its own passes
        f.Skills.RefreshDice(sneak);
        Assert.Empty(sides); // not 6 s yet
        sides.Clear();
        f.Skills.SetActionMode(sneak, SkillIds.ModeStealth, true);
        f.Skills.SetActionMode(sneak, SkillIds.ModeDetect, true);
        f.Tick(2f);
        f.Skills.RefreshDice(sneak);
        Assert.Empty(sides);
        f.Tick(1.1f);
        f.Skills.RefreshDice(sneak);
        // In stealth: Hide and Move Silently d20s; in detect mode: d20s for Spot and Listen.
        Assert.Equal(new[] { 20, 20, 20, 20 }, sides);
    }

    [DataFact]
    public void ADestroyedCreaturesStealthDiceAreForgotten()
    {
        var f = FlatArea();
        var watcher = f.Spawn("watcher", 10, 10, Commoner);
        var sneak = f.Spawn("sneak", 13, 10, Hostile);
        f.Skills.SetActionMode(sneak, SkillIds.ModeStealth, true);
        f.Skills.DiceOf(watcher);
        f.Skills.DiceOf(sneak);
        Assert.True(f.Skills.HasStealthDice(sneak.Id));
        f.World.Destroy(sneak);
        Assert.False(f.Skills.HasStealthDice(sneak.Id));
        f.Skills.DiceOf(sneak);
        Assert.False(f.Skills.HasStealthDice(sneak.Id));
        Assert.True(f.Skills.HasStealthDice(watcher.Id));
    }

    [DataFact]
    public void AnInvisibleCreatureIsHeardOnlyAtCloseRange()
    {
        var f = FlatArea();
        var k = EffectConstants.Of(f.World);
        var fx = f.World.System<EffectSystem>();
        var watcher = f.Spawn("watcher", 20, 20, Commoner);
        watcher.AppearanceType = 6; // human: PREFATCKDIST 1.7
        var near = f.Spawn("near", 23.4f, 20, Hostile);
        var far = f.Spawn("far", 20, 23.6f, Hostile);
        foreach (var t in new[] { near, far })
        {
            t.AppearanceType = 6; // HITDIST 0.3
            fx.Apply(new Effect { Type = k["EFFECT_TYPE_INVISIBILITY"], SubType = k.Magical, Ints = new[] { 1 } }, k.Permanent, t, 0);
        }
        Assert.Equal(3.5f, f.World.System<PerceptionSystem>().CloseRange(watcher, near), 3);
        f.World.System<PerceptionSystem>().Update(watcher);
        Assert.DoesNotContain(near.Id, watcher.Society.Seen);
        Assert.Contains(near.Id, watcher.Society.Heard);
        Assert.DoesNotContain(far.Id, watcher.Society.Heard);
    }

    [DataFact]
    public void ShortAndMediumPerceptionSeeFurtherAndHearLessInCombat()
    {
        var f = FlatArea();
        var c = f.Spawn("c", 20, 20, Commoner);
        var perception = f.World.System<PerceptionSystem>();
        c.PerceptionRange = 8;
        perception.Ranges(c, out float sight, out float hearing);
        Assert.Equal((10f, 10f), (sight, hearing));
        c.InCombat = true;
        perception.Ranges(c, out sight, out hearing);
        Assert.Equal((28f, 15f), (sight, hearing));
        c.PerceptionRange = 10;
        perception.Ranges(c, out sight, out hearing);
        Assert.Equal((35f, 20f), (sight, hearing));
    }

    [DataFact]
    public void AtNightAnObserverWithoutLightSpotsWorseAndALitHiderIsEasier()
    {
        var f = FlatArea();
        var k = EffectConstants.Of(f.World);
        var fx = f.World.System<EffectSystem>();
        var watcher = f.Spawn("watcher", 10, 10, Commoner);
        var sneak = f.Spawn("sneak", 13, 10, Hostile);
        f.World.Clock.Hour = 12;
        Assert.Equal(0, f.Skills.NightModifier(watcher, sneak));
        f.World.Clock.Hour = 22;
        Assert.Equal(-5, f.Skills.NightModifier(watcher, sneak));
        fx.Apply(new Effect { Type = k.VisualEffect, Ints = new[] { 176, 0 }, Floats = new[] { 1f }, Vectors = new Vector3[2] }, k.Permanent, sneak, 0); // VFX_DUR_LIGHT_WHITE_20
        Assert.Equal(5, f.Skills.NightModifier(watcher, sneak));
        fx.Apply(new Effect { Type = k.VisualEffect, Ints = new[] { 182, 0 }, Floats = new[] { 1f }, Vectors = new Vector3[2] }, k.Permanent, watcher, 0); // VFX_DUR_DARKVISION
        Assert.Equal(10, f.Skills.NightModifier(watcher, sneak));
        f.World.Clock.Hour = 18; // the dusk hour itself isn't night
        Assert.Equal(0, f.Skills.NightModifier(watcher, sneak));
    }

    [DataFact]
    public void ACreaturesOwnLightCountsByItsFeetAtNight()
    {
        var f = FlatArea();
        var watcher = f.Spawn("watcher", 10, 10, Commoner);
        var sneak = f.Spawn("sneak", 13, 10, Hostile);                    // 3 m: about 10 feet
        f.World.Clock.Hour = 22;
        Assert.Equal(-5, f.Skills.NightModifier(watcher, sneak));
        ForkLight.Set(f.World, watcher, 0, 5, 0, "sigil");                  // a candle: shadowy 5 feet
        Assert.Equal(5, ForkLight.Feet(watcher));
        Assert.Equal(-5, f.Skills.NightModifier(watcher, sneak));         // the hider is past its edge
        ForkLight.Set(f.World, watcher, 0, 10, 0, "sigil");                 // the same source: replaced, not added
        Assert.Equal(new ForkLight.Glow(0, 10, 0xFFFFFF), ForkLight.Of(watcher));
        Assert.Equal(0, f.Skills.NightModifier(watcher, sneak));
        ForkLight.Set(f.World, watcher, 20, 40, 0xFF8000, "torch");         // the farther source counts
        Assert.Equal(40, ForkLight.Feet(watcher));
        ForkLight.Set(f.World, watcher, 0, 0, 0, "torch");
        ForkLight.Set(f.World, watcher, 0, 0, 0, "sigil");                  // both feet 0: gone
        Assert.Null(ForkLight.Of(watcher));
        Assert.Equal(-5, f.Skills.NightModifier(watcher, sneak));
        ForkLight.Set(f.World, sneak, 0, 5, 0x80FF80, "sigil");             // a lit hider
        Assert.Equal(5, f.Skills.NightModifier(watcher, sneak));

        var w = new MessageWriter(MessageType.Appearance);
        new Appearance { GlowBright = 0, GlowShadowy = 5, GlowRgb = 0x80FF80 }.Write(w);
        var back = Appearance.Read(new MessageReader(w.ToArray()));
        Assert.Equal((0, 5, 0x80FF80), (back.GlowBright, back.GlowShadowy, back.GlowRgb));
    }

    [DataFact]
    public void DarkvisionSeesOnlyAsFarAsItsRangeAtNightAndClassicRulesHaveNoLimit()
    {
        var f = FlatArea();
        var watcher = f.Spawn("watcher", 5, 10, Commoner);
        var near = f.Spawn("near", 15, 10, Hostile);   // 10 m
        var far = f.Spawn("far", 30, 10, Hostile);     // 25 m: past the usual 60 feet (18.3 m)
        f.World.Clock.Hour = 22;
        Assert.Equal(-5, f.Skills.NightModifier(watcher, near));      // no night sight at all
        watcher.Feats.Add(OpenWinter.Game.Rules.CreatureRules.FeatLowLightVision);
        Assert.Equal(0, f.Skills.NightModifier(watcher, far));        // low-light isn't limited by distance
        watcher.Feats.Add(OpenWinter.Game.Rules.CreatureRules.FeatDarkvision);
        Assert.Equal(0, f.Skills.NightModifier(watcher, near));
        Assert.Equal(-5, f.Skills.NightModifier(watcher, far));       // darkvision stops at its range
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, f.Skills.NightModifier(watcher, far));        // classic rules: no limit
    }

    [DataFact]
    public void EnteringStealthInViewHidesOnlyWithHideInPlainSight()
    {
        var f = FlatArea();
        var watcher = f.Spawn("watcher", 10, 10, Commoner, pc: true);
        var sneak = f.Spawn("sneak", 15, 10, Hostile);
        var shadow = f.Spawn("shadow", 10, 15, Hostile);
        foreach (var s in new[] { sneak, shadow }) { s.Skills[SkillIds.Hide] = 40; s.Skills[SkillIds.MoveSilently] = 40; }
        shadow.Feats.Add(SkillIds.FeatHideInPlainSight);
        f.Tick(1f);
        Assert.Contains(sneak.Id, watcher.Society.Seen);
        Assert.Contains(shadow.Id, watcher.Society.Seen);

        f.Skills.SetActionMode(sneak, SkillIds.ModeStealth, true);
        f.Skills.SetActionMode(shadow, SkillIds.ModeStealth, true);
        f.Tick(10f);
        Assert.Contains(sneak.Id, watcher.Society.Seen);
        Assert.Contains(sneak.Id, watcher.Society.Heard);
        Assert.DoesNotContain(shadow.Id, watcher.Society.Seen);
        Assert.DoesNotContain(shadow.Id, watcher.Society.Heard);
    }

    [DataFact]
    public void StealthHidesFromTheHidersOwnFactionButNotFromItsSummon()
    {
        var f = FlatArea();
        var sneak = f.Spawn("sneak", 15, 10, Hostile);
        var mate = f.Spawn("mate", 12, 10, Hostile);
        var pet = f.Spawn("pet", 15, 13, Hostile);
        pet.Master = sneak.Id;
        sneak.Skills[SkillIds.Hide] = 40;
        sneak.Skills[SkillIds.MoveSilently] = 40;
        f.Skills.SetActionMode(sneak, SkillIds.ModeStealth, true);
        f.Tick(12f);
        Assert.DoesNotContain(sneak.Id, mate.Society.Seen);
        Assert.DoesNotContain(sneak.Id, mate.Society.Heard);
        Assert.Contains(sneak.Id, pet.Society.Seen);
        Assert.Contains(sneak.Id, pet.Society.Heard);
    }

    [DataFact]
    public void ALoudHiderIsHeardButNotSeen()
    {
        var f = FlatArea();
        f.Skills.StealthDie = sides => Random.Shared.Next(1, sides + 1);
        var watcher = f.Spawn("watcher", 10, 10, Commoner, pc: true);
        var sneak = f.Spawn("sneak", 12, 14, Hostile);
        var k = EffectConstants.Of(f.World);
        var fx = f.World.System<EffectSystem>();
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_SKILL_INCREASE"], SubType = k.Magical, Ints = new[] { SkillIds.Hide, 50 } }, k.Permanent, sneak, 0);
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_SKILL_DECREASE"], SubType = k.Magical, Ints = new[] { SkillIds.MoveSilently, 40 } }, k.Permanent, sneak, 0);
        _out.WriteLine($"hide {f.Skills.Rank(sneak, SkillIds.Hide)} ms {f.Skills.Rank(sneak, SkillIds.MoveSilently)} listen {f.Skills.ListenTotal(watcher, sneak, 4.5f)}");
        f.Skills.SetActionMode(sneak, SkillIds.ModeStealth, true);
        f.Tick(9f);
        Assert.DoesNotContain(sneak.Id, watcher.Society.Seen);
        Assert.Contains(sneak.Id, watcher.Society.Heard);
    }

    [DataFact]
    public void GetDetectModeReadsTwoOnceHurt()
    {
        var f = FlatArea();
        var c = f.Spawn("c", 15, 10);
        c.AILevel = 2; // AI_LEVEL_NORMAL: perception every 4 s
        c.Locals.Ints["mode_set"] = 0;
        f.Tick(1f);
        f.Run("skill_mode", c);
        Assert.Equal(0, c.Locals.Ints["detect"]);
        HitPoints.Damage(f.World, c, GameObject.InvalidId, 1, 1);
        f.Tick(5f); // the next perception update
        f.Run("skill_mode", c);
        Assert.Equal(2, c.Locals.Ints["detect"]);
        Assert.True(f.Skills.SetActionMode(c, SkillIds.ModeDetect, true));
        f.Run("skill_mode", c);
        Assert.Equal(1, c.Locals.Ints["detect"]);
        Assert.True(SkillSystem.ForcesWalk(f.World, c));
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void ActiveDetectModeSearchesFurtherAndAtFullSkill()
    {
        var f = FlatArea();
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "T", 1, "", "")!;
        ((ITrappable)trap).TrapDetectDCValue = 18;
        var scout = f.Spawn("scout", 28, 20, pc: true); // only players and their associates search
        scout.Skills[SkillIds.Search] = 8;
        f.Tick(0.2f); // passive: 6 m from the trap's edge is out of reach, and 10 + 4 < 18 anyway
        Assert.DoesNotContain(scout.Id, ((ITrappable)trap).Trap.DetectedBy);

        Assert.True(f.Skills.SetActionMode(scout, SkillIds.ModeDetect, true));
        f.Tick(6.2f); // next round: active (6 m reach), full skill 10 + 8 = 18
        Assert.Contains(scout.Id, ((ITrappable)trap).Trap.DetectedBy);
    }

    // ------------------------------------------------------------------ lore

    [DataFact]
    public void KeenSenseKeepsScriptDetectActiveAndSearchesAtFullRange()
    {
        var f = FlatArea();
        var trap = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "T", 1, "", "")!;
        ((ITrappable)trap).TrapDetectDCValue = 18;
        var scout = f.Spawn("scout", 27, 20, pc: true);
        scout.Skills[SkillIds.Search] = 8;
        scout.Feats.Add(SkillIds.FeatKeenSense);
        scout.Locals.Ints["mode"] = 0;
        scout.Locals.Ints["mode_set"] = 1;
        scout.Locals.Ints["mode_on"] = 0;
        f.Run("skill_mode", scout);
        Assert.Equal(1, scout.Locals.Ints["mode_now"]);
        Assert.Equal(1, scout.Locals.Ints["detect"]);
        Assert.False(SkillSystem.ForcesWalk(f.World, scout));
        Assert.DoesNotContain(f.Output.Notes, n => n.Kind == "action-mode");
        f.Tick(0.2f);
        Assert.Contains(scout.Id, ((ITrappable)trap).Trap.DetectedBy);
        AssertNoScriptErrors(f);
    }

    [DataFact]
    public void PlayersIdentifyWhatTheirLoreCovers()
    {
        var f = FlatArea();
        var sage = f.Spawn("sage", 10, 10, pc: true);
        var oaf = f.Spawn("oaf", 12, 10, pc: true);
        sage.Skills[SkillIds.Lore] = 10;
        int limit = f.Skills.LoreLimit(sage);
        Assert.Equal(2500, limit);
        Assert.Equal(5, f.Skills.LoreLimit(oaf));

        foreach (var who in new[] { sage, oaf })
        {
            who.Locals.Strings["resref"] = "nw_it_mring001";
            who.Locals.Ints["on_ground"] = 1;
            f.Run("skill_items", who);
            Assert.Equal(0, who.Locals.Ints["made_identified"]);
        }
        var sageRing = f.World.Get<Item>(sage.Locals.Objects["made"])!;
        var oafRing = f.World.Get<Item>(oaf.Locals.Objects["made"])!;
        int value = (int)f.World.Inventory.Rules.UnitValue(sageRing, true);
        _out.WriteLine($"ring value {value}");
        Assert.InRange(value, 6, limit);

        f.World.Inventory.MoveTo(sageRing, sage, actor: sage);
        f.World.Inventory.MoveTo(oafRing, oaf, actor: oaf);
        Assert.True(sageRing.Identified);
        Assert.False(oafRing.Identified);
        Assert.Contains(f.Output.Notes, n => n.Kind == "item-identified" && n.Player == sage);
        AssertNoScriptErrors(f);
    }

    // ------------------------------------------------------------------ animal empathy and parry

    [DataFact]
    public void AnimalEmpathyDominatesAnAnimalForATurnPerLevel()
    {
        var f = FlatArea();
        var druid = f.Spawn("druid", 10, 10, pc: true);
        druid.Skills[SkillIds.AnimalEmpathy] = 10;
        var wolf = f.Spawn("wolf", 12, 10, Hostile);
        wolf.Race = SkillIds.RaceAnimal;
        var guard = f.Spawn("guard", 14, 10);
        // Request 705: the tabletop rules let only wild empathy act on a creature; ranks alone are the original's way.
        f.UseSkill(druid, SkillIds.AnimalEmpathy, wolf);
        Assert.Equal(GameObject.InvalidId, wolf.Master);
        f.M.Ints["OW_RULES_CLASSIC"] = 1;
        f.UseSkill(druid, SkillIds.AnimalEmpathy, guard); // humans aren't animals
        Assert.Equal(GameObject.InvalidId, guard.Master);

        f.UseSkill(druid, SkillIds.AnimalEmpathy, wolf); // 10 + 10 vs DC 15 + 0 hit dice
        Assert.Equal(druid.Id, wolf.Master);
        Assert.Contains(wolf.Effects, e => e.Type == SkillIds.EffectDominated);
        f.Tick(61f); // one turn for a creature without levels
        Assert.Equal(GameObject.InvalidId, wolf.Master);
        Assert.Equal(Hostile, wolf.Faction);
    }

    [DataFact]
    public void ParryModeParriesAndRipostes()
    {
        var f = FlatArea();
        var duelist = f.Spawn("duelist", 10, 10);
        var brute = f.Spawn("brute", 11, 10, Hostile);
        duelist.Skills[SkillIds.Parry] = 15;
        Assert.Equal((false, false), f.Skills.TryParry(duelist, brute, 12)); // not in parry mode
        duelist.ActionModes.Add(SkillIds.ModeParry);
        Assert.Equal((true, true), f.Skills.TryParry(duelist, brute, 12));    // 10 + 15 = 25: 13 over
        Assert.Equal((false, false), f.Skills.TryParry(duelist, brute, 12));  // one attack, one parry a round
        f.Tick(6.1f);
        f.Rolls.Enqueue(1);
        Assert.Equal((true, false), f.Skills.TryParry(duelist, brute, 12));   // 1 + 15 = 16
    }

    // ------------------------------------------------------------------ use magic device

    [DataFact]
    public void UseMagicDeviceEmulatesAClassRestriction()
    {
        var f = FlatArea();
        var rogue = f.Spawn("rogue", 10, 10);
        rogue.Classes.Add(new CreatureClass { Class = SkillIds.ClassRogue, Level = 5 });
        var wand = f.Give(rogue, "nw_it_gem001");
        wand.Properties.Add(new ItemProperty { Type = SkillIds.IpUseLimitationClass, SubType = 10, DurationType = 2 }); // wizards only
        int need = f.Skills.UseMagicDeviceRequirement(wand, SkillSystem.Emulation.Class);
        Assert.True(need > 0);
        Assert.False(f.Skills.CanUseItem(rogue, wand, out _));
        bool ShownMet() => System.Text.Json.JsonSerializer.SerializeToElement(f.World.Inventory.ItemInfo(wand, rogue))
            .GetProperty("requirements").EnumerateArray().All(r => r.GetProperty("met").GetBoolean());
        wand.Identified = true;
        Assert.False(ShownMet());
        rogue.Skills[SkillIds.UseMagicDevice] = need;
        Assert.True(f.Skills.CanUseItem(rogue, wand, out int required));
        Assert.Equal(need, required);
        Assert.True(ShownMet());                                    // the icon isn't red when UMD gets past it
    }

    [DataFact]
    public void AMagicalTrapIsForRoguesOrAVariantThatLetsOthersOnTheTabletopOnly()
    {
        var f = FlatArea();
        // traps.2da with the fork's optional ForkMagic column: the first trap is magical.
        var old = f.World.Resources.TwoDA("traps");
        var text = new System.Text.StringBuilder("2DA V2.0\n\n   " + string.Join(" ", old.Columns) + " ForkMagic\n");
        for (int r = 0; r < old.RowCount; r++)
            text.Append(r).Append("  ").Append(string.Join(" ", old.Columns.Select(c => old.Get(r, c).Length == 0 ? "****" : old.Get(r, c)))).Append(r == 0 ? " 1" : " ****").Append("\n");
        var source = new MemorySource("magic traps");
        source.Set(ResKey.Of("traps", ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(text.ToString()));
        f.World.Resources.AddFirst(source);
        f.World.Resources.ClearCaches();
        var skills = f.World.System<SkillSystem>();
        Creature Disarmer(string tag, int cls)
        {
            var c = f.Spawn(tag, 23, 20, pc: true);
            c.Classes.Add(new CreatureClass { Class = cls, Level = 5 });
            c.Skills[SkillIds.DisableTrap] = 40;
            return c;
        }
        GameObject Trap() => TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "MAGIC_TRAP", 1, "", "")!;
        var fighter = Disarmer("fighter", 4);
        var rogue = Disarmer("rogue", SkillIds.ClassRogue);
        Assert.False(skills.DisableTrap(fighter, Trap(), 0));                            // a magical trap: not for a fighter
        Assert.True(skills.DisableTrap(rogue, Trap(), 0));
        Assert.True(skills.DisableTrap(fighter, Trap(), SkillIds.SubSkillFlagTrap));     // flagging is open to all
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.True(skills.DisableTrap(fighter, Trap(), 0));                             // the classic rules: nothing changes
    }

    [DataFact]
    public void ATrapBreakerSmashesAFoundTrapWithAMeleeAttackAndSetsItOffOnAMiss()
    {
        var f = FlatArea();
        var combat = f.World.System<OpenWinter.Game.Combat.CombatSystem>();
        var barbarian = f.Spawn("barb", 20, 20, pc: true);
        barbarian.Position = new Vector3(20.5f, 20, 0);
        GameObject Trap(int dc)
        {
            var t = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "BREAK_TRAP", 1, "", "")!;
            ((ITrappable)t).TrapDisarmDCValue = dc;
            TrapSystem.SetDetected(f.World, t, barbarian, true);
            return t;
        }
        Assert.Equal(OpenWinter.Game.Combat.CombatSystem.BreakNo, combat.BreakTrap(barbarian, Trap(5)));                       // no Trap Breaker
        barbarian.Locals.Ints[OpenWinter.Game.Progression.ForkVariantEffects.TrapBreakLocal] = 1;
        combat.Dice = new OpenWinter.Game.Combat.ScriptedDice(1, 20);
        var easy = Trap(30);
        Assert.Equal(OpenWinter.Game.Combat.CombatSystem.BreakDisarmed, combat.BreakTrap(barbarian, easy));                    // a natural 20 beats any DC
        f.World.Step(0.1f);                                                                                                  // a trigger trap goes a moment later
        Assert.False(((ITrappable)easy).IsTrapped);
        OpenWinter.Game.Combat.TurnEconomy.NewRound(barbarian);
        combat.Dice = new OpenWinter.Game.Combat.ScriptedDice(1, 1);
        var hard = Trap(5);
        Assert.Equal(OpenWinter.Game.Combat.CombatSystem.BreakMissed, combat.BreakTrap(barbarian, hard));                      // a roll of 1 loses
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(OpenWinter.Game.Combat.CombatSystem.BreakClassic, combat.BreakTrap(barbarian, Trap(5)));
    }

    [DataFact]
    public void ATrapWithAnAttackBonusRollsToHitAndATrapSenseHolderIsHarderToHitAndAMissLeavesTheScriptUnrun()
    {
        var f = FlatArea();
        var victim = f.Spawn("victim", 20.5f, 20, pc: true);
        GameObject Trap(int bonus)
        {
            var t = TrapSystem.CreateAt(f.World, 0, new Location(f.Area.Id, new Vector3(20, 20, 0), 0), 2f, "ATK_TRAP", 1, "", "")!;
            if (bonus > -100) t.Locals.Ints[TrapSystem.AttackLocal] = bonus;
            return t;
        }
        int ac = CreatureRules.ArmorClass(f.World, victim, null).Total;
        void Die(int n) => OpenWinter.Game.Rules.ForkConditions.D20 = () => n;
        try
        {
            Die(10);
            Assert.Equal(TrapSystem.AttackNone, TrapSystem.Attack(f.World, Trap(-1000), victim));            // no bonus given: no attack roll, as before
            Assert.Equal(TrapSystem.AttackHit, TrapSystem.Attack(f.World, Trap(ac - 10), victim));             // 10 + bonus = its armour class: hits
            Assert.Equal(TrapSystem.AttackMissed, TrapSystem.Attack(f.World, Trap(ac - 11), victim));
            Die(20); Assert.Equal(TrapSystem.AttackHit, TrapSystem.Attack(f.World, Trap(-50), victim));          // a natural 20 hits whatever
            Die(1); Assert.Equal(TrapSystem.AttackMissed, TrapSystem.Attack(f.World, Trap(50), victim));        // and a 1 misses
            var miss = Trap(ac - 11);
            Die(10);
            TrapSystem.Fire(f.World, miss, victim);
            Assert.Equal(0, miss.Locals.Ints[TrapSystem.AttackResultLocal]);
            // A barbarian of level 6 has trap sense +2, which counts on its armour class against the trap's attack as well.
            victim.Classes.Add(new CreatureClass { Class = NwRules.ClassBarbarian, Level = 6 });
            int guarded = CreatureRules.ArmorClass(f.World, victim, null).Total + TrapSystem.AttackArmour(f.World, victim);
            Assert.Equal(ac + 2, guarded);
            Assert.Equal(TrapSystem.AttackMissed, TrapSystem.Attack(f.World, Trap(ac - 10), victim));
            f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            Assert.Equal(TrapSystem.AttackNone, TrapSystem.Attack(f.World, Trap(50), victim));               // the classic rules: none
        }
        finally { OpenWinter.Game.Rules.ForkConditions.D20 = null; }
    }

    [DataFact]
    public void ALockedDoorGivesWayToAStrengthCheckAndAContainerOnlyUnlocks()
    {
        var f = FlatArea();
        var combat = f.World.System<OpenWinter.Game.Combat.CombatSystem>();
        var pc = f.Spawn("strong", 20, 20, pc: true);
        var door = new Door { Tag = "locked_door", Locked = true, Hardness = 5, HitPoints = 10, CurrentHitPoints = 10 };
        f.World.AddToArea(door, f.Area, new Vector3(21, 20, 0), 0);
        var chest = new Placeable { Tag = "locked_chest", Locked = true, Hardness = 5, HitPoints = 10, CurrentHitPoints = 10 };
        f.World.AddToArea(chest, f.Area, new Vector3(20, 21, 0), 0);
        Assert.Equal(16, OpenWinter.Game.Combat.CombatSystem.BreakDc(door));
        door.Hardness = 8;
        Assert.Equal(28, OpenWinter.Game.Combat.CombatSystem.BreakDc(door));
        door.Locals.Ints[OpenWinter.Game.Combat.CombatSystem.BreakDcLocal] = 21;
        Assert.Equal(21, OpenWinter.Game.Combat.CombatSystem.BreakDc(door));
        try
        {
            OpenWinter.Game.Rules.ForkConditions.D20 = () => 1;                                               // a natural 1 holds
            OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
            Assert.Equal(OpenWinter.Game.Combat.CombatSystem.ForceHeld, combat.ForceOpen(pc, door));
            Assert.True(door.Locked);
            OpenWinter.Game.Rules.ForkConditions.D20 = () => 20;
            OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
            Assert.Equal(OpenWinter.Game.Combat.CombatSystem.ForceOpened, combat.ForceOpen(pc, door));
            Assert.False(door.Locked);
            Assert.True(door.Broken);
            OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
            Assert.Equal(OpenWinter.Game.Combat.CombatSystem.ForceCannot, combat.ForceOpen(pc, door));       // already broken
            Assert.Equal(OpenWinter.Game.Combat.CombatSystem.ForceOpened, combat.ForceOpen(pc, chest));
            Assert.False(chest.Locked);
            Assert.False(chest.IsDestroyed);
            chest.Locked = true;
            OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
            f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            Assert.Equal(OpenWinter.Game.Combat.CombatSystem.ForceClassic, combat.ForceOpen(pc, chest));
        }
        finally { OpenWinter.Game.Rules.ForkConditions.D20 = null; }
    }

    [DataFact]
    public void ControlWaterFloodsAndDrainsThePoolAndPutsItBack()
    {
        var f = PoolArea();
        var area = f.Area;
        var onLand = f.Spawn("land", 2, 5, Commoner, pc: true);
        var inPool = f.Spawn("pool", 5, 5, Commoner, pc: true);
        Assert.False(CreatureRules.IsSwimming(f.World, onLand));
        Assert.True(CreatureRules.IsSwimming(f.World, inPool));
        int version = area.Walkmesh.Version;

        // Raise it ten feet over the whole pool area: the land goes under.
        int up = ForkWater.Add(f.World, area, new Vector2(-1, -1), new Vector2(11, 11), 10f);
        Assert.True(up > 0);
        Assert.True(area.Walkmesh.Version > version);
        Assert.True(CreatureRules.IsSwimming(f.World, onLand));
        Assert.Equal(10f, ForkWater.Level(area, 2, 5));
        Assert.Equal(0f, ForkWater.Level(area, 20, 5));
        Assert.Contains(f.Output.Notes, n => n.Kind == ForkWater.Notice);
        // A placeable's footprint taken away keeps the flood, and the revert still finds the authored ground.
        area.Walkmesh.Add(new(1, 1, 0), new(2, 1, 0), new(2, 2, 0), 4, true, 77);
        Assert.True(area.Walkmesh.RemoveOwner(77));
        Assert.True(CreatureRules.IsSwimming(f.World, onLand));
        Assert.Equal(1, ForkWater.Remove(f.World, area, up));
        Assert.False(CreatureRules.IsSwimming(f.World, onLand));
        Assert.True(CreatureRules.IsSwimming(f.World, inPool));
        Assert.False(area.Locals.Strings.ContainsKey(ForkWater.PatchLocal));
        Assert.Equal(0, ForkWater.Remove(f.World, area, 0));

        // Lower the pool five feet (ten deep: still deep) and then three more (two left: a puddle).
        int five = ForkWater.Add(f.World, area, new Vector2(4, 0), new Vector2(6, 10), -5f);
        Assert.True(CreatureRules.IsSwimming(f.World, inPool));
        int eight = ForkWater.Add(f.World, area, new Vector2(4, 0), new Vector2(6, 10), -3f);
        Assert.False(CreatureRules.IsSwimming(f.World, inPool));
        Assert.Equal(-8f, ForkWater.Level(area, 5, 5));
        Assert.Equal(1, ForkWater.Remove(f.World, area, eight));
        Assert.True(CreatureRules.IsSwimming(f.World, inPool));
        Assert.Equal(1, ForkWater.Remove(f.World, area, five));

        // How deep this water is can be said by the area; a shallow pool dries at once.
        area.Locals.Floats[ForkWater.DepthLocal] = 5f;
        ForkWater.Add(f.World, area, new Vector2(4, 0), new Vector2(6, 10), -1f);
        Assert.False(CreatureRules.IsSwimming(f.World, inPool));
        Assert.Equal(1, ForkWater.Remove(f.World, area, 0));
        Assert.True(CreatureRules.IsSwimming(f.World, inPool));

        // A circle, nothing laid for nothing, and classic rules.
        Assert.Equal(0, ForkWater.Add(f.World, area, new Vector2(2, 5), 0f, 10f));
        Assert.Equal(0, ForkWater.Add(f.World, area, new Vector2(2, 5), 3f, 0f));
        Assert.True(ForkWater.Add(f.World, area, new Vector2(2, 5), 3f, 10f) > 0);
        Assert.True(CreatureRules.IsSwimming(f.World, onLand));
        ForkWater.Remove(f.World, area, 0);
        f.World.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkWater.Add(f.World, area, new Vector2(2, 5), 3f, 10f));
    }

    [DataFact]
    public void ATerrainIllusionIsDrawnOnlyForThoseWhoHaveNotSeenThroughIt()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        var output = new RecordingOutput();
        w.Output = output;
        var area = AreaInstancing.CreateTerrain(w, "ttr01", 8, 8, "circle=4,4,2,water", "illusion", "Illusion")!;
        Creature Pc(string tag)
        {
            var c = new Creature { Tag = tag, Race = 6, CurrentHitPoints = 20, MaxHitPoints = 20, Name = new LocString(tag) };
            c.Player = new PlayerSession { Connection = LoopbackConnection.CreatePair().Server, PlayerName = tag, Creature = c };
            w.AddToArea(c, area, new Vector3(4, 4, 0), 0);
            return c;
        }
        var believer = Pc("believer"); var doubter = Pc("doubter");
        var real = (TileInfo[])area.Tiles.Clone();
        int version = area.Walkmesh.Version;
        int Tiles(Creature to, int from) => output.Notes.Skip(from).Where(n => n.Kind == "area-tiles" && n.Player == to)
            .Sum(n => System.Text.Json.JsonSerializer.SerializeToElement(n.Data).GetProperty("tiles").GetArrayLength());

        Assert.Equal(-2, ForkTerrainIllusion.Create(w, area, "nonsense"));
        Assert.Equal(-1, ForkTerrainIllusion.Disbelieve(w, area, 99, doubter));
        int id = ForkTerrainIllusion.Create(w, area, "rect=0,0,2,2,hill");
        Assert.True(id > 0);
        // Both are drawn the false ground; the real tiles and the walkmesh are not touched.
        Assert.True(Tiles(believer, 0) > 0);
        Assert.Equal(Tiles(believer, 0), Tiles(doubter, 0));
        Assert.Equal(real, area.Tiles);
        Assert.Equal(version, area.Walkmesh.Version);
        Assert.NotEqual(real[0], ForkTerrainIllusion.TilesFor(area, believer)[0]);
        Assert.Same(area.Tiles, ForkTerrainIllusion.TilesFor(area, null));
        Assert.Equal(1, ForkTerrainIllusion.Sees(area, id, doubter));

        // The doubter's Will save: he is sent the real tiles, the other keeps the illusion.
        int mark = output.Notes.Count;
        Assert.Equal(1, ForkTerrainIllusion.Disbelieve(w, area, id, doubter));
        Assert.Equal(2, ForkTerrainIllusion.Disbelieve(w, area, id, doubter));
        Assert.Equal(Tiles(doubter, 0) / 2, Tiles(doubter, mark));
        Assert.Equal(0, Tiles(believer, mark));
        Assert.Equal(2, ForkTerrainIllusion.Sees(area, id, doubter));
        Assert.Equal(1, ForkTerrainIllusion.Sees(area, id, believer));
        Assert.Equal(real, ForkTerrainIllusion.TilesFor(area, doubter));
        Assert.NotEqual(real, ForkTerrainIllusion.TilesFor(area, believer));

        // Ending it sends only those who still saw it the real ground again.
        mark = output.Notes.Count;
        Assert.Equal(1, ForkTerrainIllusion.End(w, area, id));
        Assert.True(Tiles(believer, mark) > 0);
        Assert.Equal(0, Tiles(doubter, mark));
        Assert.Equal(-1, ForkTerrainIllusion.Sees(area, id, believer));
        Assert.Same(area.Tiles, ForkTerrainIllusion.TilesFor(area, believer));
        Assert.Equal(0, ForkTerrainIllusion.End(w, area, 0));

        // The real ground can still be painted for everyone under a standing illusion, which is then drawn again over it.
        int again = ForkTerrainIllusion.Create(w, area, "rect=0,0,2,2,hill");
        mark = output.Notes.Count;
        Assert.Equal(1, AreaInstancing.PaintTerrain(w, area, "rect=0,0,1,1,water"));
        Assert.True(Tiles(believer, mark) > 0);
        Assert.Equal(1, ForkTerrainIllusion.End(w, area, again));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(-4, ForkTerrainIllusion.Create(w, area, "rect=0,0,2,2,hill"));
    }
}
