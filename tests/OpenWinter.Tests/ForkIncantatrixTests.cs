using System.Numerics;
using System.Reflection;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The incantatrix: metamagic used on the fly, and the school she gives up.</summary>
public class ForkIncantatrixTests
{
    const int EmpowerFeat = 11, ExtendFeat = 12, MaximizeFeat = 25, QuickenFeat = 29, StillFeat = 37, CraftWand = 946;
    const int Empower = 1, Extend = 2, Maximize = 4, Quicken = 8, Still = 32;
    const int Fireball = 58, MageArmor = 102, Wizard = 10, Abjuration = 1, Conjuration = 2, FocusFeat = 27620;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup(params int[] feats)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Incant");
        var w = f.Server.World;
        var source = new MemorySource("incantatrix");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_abiluses", "   Feat Base Ability\n0  27610 3 3\n");
        Table("fork_pickone", "   Class Level Feat School\n0  200 1 27620 2\n1  200 1 27621 4\n");
        Table("fork_banschool", "   Feat School NoCast\n0  27620 2 0\n");
        SparseRows.Densify(source);
        w.Resources.AddFirst(source);
        var pc = session.Creature!;
        pc.Feats.AddRange(feats);
        return (f, pc, w);
    }

    [DataFact]
    public void EachAbilityOffersTheMetamagicTheBookAllows()
    {
        var (fx, pc, w) = Setup(EmpowerFeat, ExtendFeat, QuickenFeat, StillFeat); using var _ = fx;
        int[] Of(int ability) => ForkIncantatrix.Choices(w, pc, ability).Select(m => m.Meta).ToArray();
        Assert.Equal([Empower, Extend, Quicken, Still], Of(ForkIncantatrix.FeatInstant1));
        Assert.Equal([Empower, Extend], Of(ForkIncantatrix.FeatCooperative));                // no Quicken or Still
        Assert.Equal([Empower, Extend, Quicken], Of(ForkIncantatrix.FeatSpellTrigger));      // no Still
        Assert.Equal([Extend], Of(ForkIncantatrix.FeatMetamagicEffect));                     // only what a spell in effect can take
        Assert.Equal(33, ForkIncantatrix.Dc(5));                                             // 18 + 3 x level, the page's wall of fire
        Assert.Equal(45, ForkIncantatrix.Dc(9));
    }

    [DataFact]
    public void ImprovedMetamagicTakesALevelOffEachButNeverTheLast()
    {
        var (fx, pc, w) = Setup(ForkIncantatrix.FeatImprovedMetamagic); using var _ = fx;
        Assert.Equal(2, ForkMetaMagic.TotalCost(w, pc, Maximize));
        Assert.Equal(1, ForkMetaMagic.TotalCost(w, pc, Extend));
        Assert.Equal(3, ForkMetaMagic.TotalCost(w, pc, Maximize | Empower));                 // each of them: 2 + 1
        Assert.Equal(3, ForkMetaMagic.TotalCost(w, null, Maximize));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(3, ForkMetaMagic.TotalCost(w, pc, Maximize));
    }

    [DataFact]
    public void UsesPerDayFollowIntelligence()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        pc.Abilities[NwRules.AbilityInt] = 16;
        int mod = CreatureRules.AbilityModifier(w, pc, NwRules.AbilityInt);
        Assert.Equal(3 + mod, ForkIncantatrix.AbilityUses(w, pc, 27610, 3));
        Assert.Equal(7, ForkIncantatrix.AbilityUses(w, pc, 1234, 7));                         // a feat not in the table
    }

    [DataFact]
    public void InstantMetamagicWaitsUntilASpellCanTakeItWithinTheHighestSlot()
    {
        var (fx, pc, w) = Setup(MaximizeFeat); using var _ = fx;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = 7 });                     // slots up to level 4
        pc.Abilities[NwRules.AbilityInt] = 18;
        Assert.Equal(4, ForkIncantatrix.HighestSlotLevel(w, pc, Wizard));
        pc.Locals.Ints[ForkIncantatrix.InstantLocal] = Maximize;
        Assert.Equal(0, ForkIncantatrix.TakeInstant(w, pc, Fireball, Wizard, 3, 0));          // 3 + 3 is above 4: it waits
        Assert.Equal(Maximize, pc.Locals.Ints[ForkIncantatrix.InstantLocal]);
        Assert.Equal(0, ForkIncantatrix.TakeInstant(w, pc, Fireball, Wizard, 1, Maximize));   // already on the slot
        Assert.Equal(Maximize, ForkIncantatrix.TakeInstant(w, pc, Fireball, Wizard, 1, 0));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkIncantatrix.InstantLocal));
    }

    [DataFact]
    public void SuddenMetamagicIsKeptWhenItCannotApplyAndAddsToTheSlotsOwn()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        pc.Locals.Ints[ForkMetaMagic.SuddenLocal] = Maximize;
        Assert.Equal(0, ForkMetaMagic.TakeSudden(w, pc, MageArmor, 0));                       // nothing to maximize
        Assert.Equal(Maximize, pc.Locals.Ints[ForkMetaMagic.SuddenLocal]);
        Assert.Equal(Maximize, ForkMetaMagic.TakeSudden(w, pc, Fireball, Empower));           // on top of the slot's Empower
        Assert.False(pc.Locals.Ints.ContainsKey(ForkMetaMagic.SuddenLocal));
    }

    [DataFact]
    public void AWandTakesTheArmedMetamagicForExtraCharges()
    {
        var (fx, pc, w) = Setup(MaximizeFeat); using var _ = fx;
        var wand = new Item { BaseItem = 46, StackSize = 1, ResRef = "t", Tag = "t", Charges = 10 };
        pc.Locals.Ints[ForkIncantatrix.TriggerLocal] = Maximize;
        Assert.Equal((0, 0), ForkIncantatrix.TakeTrigger(w, pc, wand, Fireball, 1));          // can't make wands
        pc.Feats.Add(CraftWand);
        wand.Charges = 3;
        Assert.Equal((0, 0), ForkIncantatrix.TakeTrigger(w, pc, wand, Fireball, 1));          // 1 + 3 charges needed
        wand.Charges = 10;
        Assert.Equal((Maximize, 3), ForkIncantatrix.TakeTrigger(w, pc, wand, Fireball, 1));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkIncantatrix.TriggerLocal));
    }

    [DataFact]
    public void TheSchoolToGiveUpIsOneOfTheGroupAndNotOneAlreadyGone()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        pc.Classes.Clear();
        var wizard = new CreatureClass { Class = Wizard, Level = 5, School = 5 };
        pc.Classes.Add(wizard);
        Assert.Equal([27620, 27621], ForkIncantatrix.PickOne(w, 200, 1));
        Assert.Empty(ForkIncantatrix.PickOne(w, 200, 4));
        Assert.True(ForkIncantatrix.PickAllowed(w, pc, 200, 1, 27620));
        Assert.False(ForkIncantatrix.PickAllowed(w, pc, 200, 4, 27620));                      // only at its level
        Assert.True(ForkIncantatrix.PickAllowed(w, pc, 200, 4, EmpowerFeat));                 // other feats aren't touched
        wizard.Barred.Add(Conjuration);
        Assert.False(ForkIncantatrix.PickAllowed(w, pc, 200, 1, 27620));                      // already given up
        Assert.True(ForkIncantatrix.GaveUp(w, pc, Conjuration));
        Assert.False(ForkIncantatrix.GaveUp(w, pc, Abjuration));
        wizard.Barred.Clear(); wizard.School = 2;                                             // conjuration's fixed opposite is transmutation
        Assert.True(ForkIncantatrix.GaveUp(w, pc, 8));
        pc.Feats.Add(FocusFeat);
        Assert.True(ForkIncantatrix.GaveUp(w, pc, Conjuration));                              // by a class feat
    }

    [DataFact]
    public void OneOfTheGroupChosenTakesTheOthersOffTheList()
    {
        const int Fighter = 4;
        int one, two;
        int level;
        {
            var (fx, pc, w) = Setup(); using var _ = fx;
            level = (pc.Classes.FirstOrDefault(c => c.Class == Fighter)?.Level ?? 0) + 1;
            var bonus = OpenWinter.Game.Progression.ProgressionRules.Plan(w, pc, new() { Class = Fighter }).BonusFeatChoices;
            Assert.True(bonus.Count > 2);
            (one, two) = (bonus.ElementAt(0), bonus.ElementAt(1));
        }
        {
            var (fx, pc, w) = Setup(); using var _ = fx;
            var source = new MemorySource("group");
            source.Set(ResKey.Of("fork_pickone", ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\n\n   Class Level Feat School\n0  {Fighter} {level} {one} ****\n1  {Fighter} {level} {two} ****\n"));
            SparseRows.Densify(source);
            w.Resources.AddFirst(source);
            List<int> Offered(params int[] chosen)
            {
                var choice = new OpenWinter.Game.Progression.LevelChoice { Class = Fighter };
                choice.Feats.AddRange(chosen);
                var plan = OpenWinter.Game.Progression.ProgressionRules.Plan(w, pc, choice);
                return plan.BonusFeatChoices.Union(plan.GeneralFeatChoices).Where(f => f == one || f == two).Order().ToList();
            }
            Assert.Equal(new[] { one, two }.Order(), Offered());
            Assert.Equal([one], Offered(one));                                                // still there, to be taken back
            Assert.Equal([two], Offered(two));
        }
    }

    [DataFact]
    public void MetamagicEffectExtendsASpellAlreadyRunning()
    {
        var (fx, pc, w) = Setup(ExtendFeat, ForkIncantatrix.FeatMetamagicEffect); using var _ = fx;
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        pc.Skills = new int[64];
        pc.Skills[OpenWinter.Game.Skills.SkillIds.Spellcraft] = 90;
        var effect = new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], SpellId = MageArmor, Creator = pc.Id };
        effect.Ints[0] = 0; effect.Ints[1] = 1;
        w.System<EffectSystem>().Apply(effect, k.Temporary, pc, 100f);
        var running = pc.Effects.Last(e => e.SpellId == MageArmor);
        float before = (float)(running.ExpiresAt - w.Time);
        Assert.True(ForkIncantatrix.Use(w, pc, ForkIncantatrix.FeatMetamagicEffect, ForkIncantatrix.SubMeta | Extend, pc.Id, pc.Location));
        var after = pc.Effects.Last(e => e.SpellId == MageArmor);
        Assert.True(after.ExpiresAt - w.Time > before * 1.9f, $"{before} -> {after.ExpiresAt - w.Time}");
    }

    [DataFact]
    public void SnatchSpellTakesOverAnothersSummonedCreature()
    {
        var (fx, pc, w) = Setup(ForkIncantatrix.FeatSnatchSpell); using var _ = fx;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = 40 });
        var enemy = w.Creatures.FromBlueprint("nw_goblina")!;
        var summon = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(enemy, pc.Area!, pc.Position + new Vector3(3, 0, 0), 0);
        w.AddToArea(summon, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        Assert.True(ForkIncantatrix.Use(w, pc, ForkIncantatrix.FeatSnatchSpell, 0, summon.Id, summon.Location));
        Assert.NotEqual(pc.Id, summon.Master);                                                 // it isn't a summoned creature yet
        summon.Master = enemy.Id;
        summon.AssociateType = OpenWinter.Game.Scripting.EffectConstants.Of(w)["ASSOCIATE_TYPE_SUMMONED"];
        ForkIncantatrix.Use(w, pc, ForkIncantatrix.FeatSnatchSpell, 0, summon.Id, summon.Location);
        Assert.Equal(pc.Id, summon.Master);                                                    // 40 caster levels against a goblin's one
    }

    // ------------------------------------------------------------------ the tabletop side of the added metamagic

    [DataFact]
    public void PersistentSpellTakesPersonalRangeOnly()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var plain = new ResMan(TestData.Paths);
        plain.AddBaseGame(includeUserOverride: false);
        var stock = new World(plain);
        var lines = Encoding.Latin1.GetString(plain.Read("spells", ResType.TwoDA)!).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        int head = lines.FindIndex(l => l.Contains("MetaMagic"));
        var columns = lines[head].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        int Row(string range) => Enumerable.Range(0, 400).First(r => SpellTable.Get(stock, r, "Range") == range && SpellTable.Exists(stock, r));
        int personal = Row("P"), touch = Row("T");
        foreach (int spell in new[] { personal, touch })
        {
            int line = lines.FindIndex(head + 1, l => l.TrimStart().Split((char[]?)null, 2)[0] == spell.ToString());
            var cells = System.Text.RegularExpressions.Regex.Matches(lines[line], "\"[^\"]*\"|\\S+").Select(m => m.Value).ToArray();
            cells[columns.IndexOf("MetaMagic") + 1] = "0x42";
            lines[line] = string.Join(' ', cells);
        }
        var source = new MemorySource("persist");
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", lines) + "\n"));
        SparseRows.Densify(source);
        rm.AddFirst(source);
        var w = new World(rm);
        Assert.Equal(0x42, SpellTable.MetaMagicMask(w, personal));
        Assert.Equal(0x02, SpellTable.MetaMagicMask(w, touch));                               // Extend stays, Persistent goes
    }

    [Fact]
    public void EnergySubstitutionChangesTheDescriptorWithTheDamage()
    {
        const int Fire = 0x400, Cold = 0x8, Sonic = 0x20000, Evil = 0x100;
        Assert.Equal([16, 32, 128, 256, 2048], Enumerable.Range(1, 5).Select(ForkMetaMagic.EnergyDamageType));   // DAMAGE_TYPE_ACID, COLD, ELECTRICAL, FIRE, SONIC
        Assert.Equal(Cold, ForkMetaMagic.SubstituteDescriptor(Fire, ForkMetaMagic.EnergyDamageType(2)));
        Assert.Equal(Sonic | Evil, ForkMetaMagic.SubstituteDescriptor(Fire | Evil, ForkMetaMagic.EnergyDamageType(5)));
        Assert.Equal(Evil, ForkMetaMagic.SubstituteDescriptor(Evil, ForkMetaMagic.EnergyDamageType(2)));   // no energy to change
        Assert.Equal(Fire, ForkMetaMagic.SubstituteDescriptor(Fire, 0));
    }

    [DataFact]
    public void EnergySubstitutionTurnsAFireballToTheChosenEnergy()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var spells = w.System<SpellSystem>();
        HashSet<int> Cast(int meta)
        {
            var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
            goblin.IsImmortal = true;
            var types = new HashSet<int>();
            void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target == goblin) types.UnionWith(by.Keys); }
            HitPoints.Damaged += Hit;
            try
            {
                spells.RunImpact(pc, new SpellCastInfo
                {
                    SpellId = Fireball, CasterLevel = 10, MetaMagic = meta, Target = goblin.Id, TargetLocation = goblin.Location,
                    ClassType = Wizard, SpellLevel = 3,
                });
                for (int i = 0; i < 4 * GameServer.TickRate; i++) fx.Server.Tick(1f / GameServer.TickRate);
            }
            finally { HitPoints.Damaged -= Hit; }
            w.Destroy(goblin);
            return types;
        }
        Assert.Equal([256], Cast(0));                                                         // fire, as it is
        for (int energy = 1; energy <= 5; energy++)
            Assert.Equal([ForkMetaMagic.EnergyDamageType(energy)], Cast(ForkMetaMagic.EnergyMeta(energy)));
        foreach (int other in new[] { Empower, Still, ForkMetaMagic.HeightenMeta(2), ForkMetaMagic.Twin })   // stacked with another metamagic
            Assert.Equal([16], Cast(ForkMetaMagic.EnergyMeta(1) | other));
        int both = ForkMetaMagic.EnergyMeta(5) | ForkMetaMagic.DelayMeta(3) | Maximize;       // each keeps its own choice or number
        Assert.Equal((5, 3), (ForkMetaMagic.EnergyOf(both), ForkMetaMagic.DelayBy(both)));
        Assert.Equal(2, ForkMetaMagic.DelayBy(ForkMetaMagic.DelayMeta(2) | Empower));
        Assert.Equal((0, 0), (ForkMetaMagic.EnergyOf(Empower), ForkMetaMagic.DelayBy(Empower)));
    }

    [DataFact]
    public void EnergySubstitutionLastsAsLongAsWhatTheSpellLeavesBehind()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var spells = w.System<SpellSystem>();
        void Script(string name, string source)
        {
            var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, w.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
        }
        const string burn = "void Burn(object t, int n) { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(n, DAMAGE_TYPE_FIRE), t); } ";
        string script = SpellTable.ImpactScript(w, Fireball);
        var hits = new List<int>();
        Creature goblin = null!;
        void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target == goblin) hits.AddRange(by.Keys); }
        void Run(double seconds) { for (int i = 0; i < seconds * GameServer.TickRate; i++) fx.Server.Tick(1f / GameServer.TickRate); }
        void Cast(int meta)
        {
            hits.Clear();
            spells.RunImpact(pc, new SpellCastInfo
            {
                SpellId = Fireball, CasterLevel = 10, MetaMagic = meta, Target = goblin.Id, TargetLocation = goblin.Location, ClassType = Wizard, SpellLevel = 3,
            });
        }
        void Goblin()
        {
            if (goblin != null) w.Destroy(goblin);
            goblin = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
            goblin.IsImmortal = true; pc.Plot = true;
        }
        int acid = ForkMetaMagic.EnergyMeta(1);
        HitPoints.Damaged += Hit;
        try
        {
            // An area of effect, past the twelve seconds the cast itself is remembered; a plain cast of the same spell meanwhile changes neither.
            Script("zz_hb", burn + "void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); Burn(t, 1); AssignCommand(GetAreaOfEffectCreator(), Burn(t, 2)); DelayCommand(0.1, Burn(t, 3)); }");
            Script(script, "void main() { ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"****\", \"zz_hb\", \"****\"), GetSpellTargetLocation(), 32.0); }");
            foreach (var (meta, type) in new[] { (acid, 16), (0, 256) })
            {
                Goblin();
                w.Module.Locals.Objects["zz_t"] = goblin.Id;
                Cast(meta);
                Run(34);
                Assert.True(hits.Count >= 12, $"{hits.Count}");
                Assert.All(hits, h => Assert.Equal(type, h));
            }
            Goblin();
            w.Module.Locals.Objects["zz_t"] = goblin.Id;
            Cast(0);                                                                          // a plain cloud next to a later changed one
            Cast(acid);
            Run(34);
            Assert.Equal(hits.Count(h => h == 16), hits.Count(h => h == 256));
            // Damage made at once and applied late.
            Script(script, "void main() { DelayCommand(15.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(5, DAMAGE_TYPE_FIRE), GetSpellTargetObject())); effect e = EffectDamage(5, DAMAGE_TYPE_FIRE); object t = GetSpellTargetObject(); DelayCommand(15.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, e, t)); }");
            Goblin();
            Cast(acid);
            Run(16);
            Assert.Contains(16, hits);
            Assert.DoesNotContain(256, hits);
            // A thing it puts down that goes off later, having the caster deal the damage (a glyph of warding).
            Script("zz_boom", burn + "void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); AssignCommand(GetLocalObject(OBJECT_SELF, \"zz_caster\"), Burn(t, 1)); Burn(t, 2); }");
            Script(script, "void main() { object g = CreateObject(OBJECT_TYPE_PLACEABLE, \"plc_chest1\", GetSpellTargetLocation()); SetLocalObject(g, \"zz_caster\", OBJECT_SELF); SetLocalObject(GetModule(), \"zz_g\", g); }");
            foreach (var (meta, type) in new[] { (acid, 16), (0, 256) })
            {
                Goblin();
                w.Module.Locals.Objects["zz_t"] = goblin.Id;
                Cast(meta);
                Run(20);
                w.Scripts!.Run("zz_boom", w.Module.Locals.Objects["zz_g"]);
                Run(1);
                Assert.Equal([type, type], hits);
            }
        }
        finally { HitPoints.Damaged -= Hit; }
    }

    /// <summary>What an energy-substituted spell has left in the world deals the same energy after the game is saved and loaded.</summary>
    [DataTheory]
    [InlineData("cloud", 8)]
    [InlineData("cloud", 0)]                                                                  // saved before its first entry
    [InlineData("delayed", 2)]
    [InlineData("delayed", 13)]
    [InlineData("glyph", 1)]
    [InlineData("glyph", 14)]
    [InlineData("spell", 2)]
    [InlineData("repeat", 2)]
    [InlineData("chain", 0)]
    [InlineData("queued", 0)]
    public void EnergySubstitutionSurvivesASavedGame(string kind, double saveAfter)
    {
        const string burn = "void Burn(object t, int n) { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(n, DAMAGE_TYPE_FIRE), t); } ";
        string now = burn + "void main() { Burn(GetSpellTargetObject(), 16); }";
        string main = kind switch
        {
            "cloud" => "void main() { ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"zz_in\", \"zz_hb\", \"****\"), GetSpellTargetLocation(), 32.0); }",
            "delayed" => burn + "void main() { object t = GetSpellTargetObject(); DelayCommand(15.0, Burn(t, 1)); effect e = EffectDamage(5, DAMAGE_TYPE_FIRE); DelayCommand(15.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, e, t)); }",
            "glyph" => "void main() { object g = CreateObject(OBJECT_TYPE_PLACEABLE, \"plc_chest1\", GetSpellTargetLocation()); SetLocalObject(g, \"zz_caster\", OBJECT_SELF); SetLocalObject(GetModule(), \"zz_g\", g); }",
            "queued" => burn + "void main() { object t = GetSpellTargetObject(); ActionWait(3.0); ActionDoCommand(Burn(t, 1)); }",
            _ => now,
        };
        int extra = kind switch { "spell" => ForkMetaMagic.DelayMeta(1), "repeat" => ForkMetaMagic.Repeat, "chain" => ForkMetaMagic.Chain, _ => 0 };
        foreach (var (meta, type) in new[] { (ForkMetaMagic.EnergyMeta(1), 16), (0, 256) })
        {
            var (fx, pc, w) = Setup(); using var _ = fx;
            using var gx = new ModuleTransitionTests.Fixture();
            foreach (var world in new[] { w, gx.Server.World })
                foreach (var (name, source) in new[]
                {
                    (SpellTable.ImpactScript(w, Fireball), main),
                    ("zz_in", burn + "void main() { Burn(GetEnteringObject(), 1); }"),
                    ("zz_hb", burn + "void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); Burn(t, 1); AssignCommand(GetAreaOfEffectCreator(), Burn(t, 2)); DelayCommand(0.1, Burn(t, 3)); }"),
                    ("zz_boom", burn + "void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); AssignCommand(GetLocalObject(OBJECT_SELF, \"zz_caster\"), Burn(t, 1)); Burn(t, 2); }"),
                })
                {
                    var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, world.Scripts!.Definitions, _ => null, out var error);
                    Assert.True(code != null, error);
                    world.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
                }
            var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
            var second = w.Creatures.FromBlueprint("nw_goblina")!;
            if (kind == "chain") w.AddToArea(second, pc.Area!, goblin.Position + new Vector3(2, 0, 0), 0);
            goblin.IsImmortal = second.IsImmortal = true; pc.Plot = true;
            w.Module.Locals.Objects["zz_t"] = goblin.Id;
            static void Run(ModuleTransitionTests.Fixture f, double seconds) { for (int i = 0; i < seconds * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate); }
            w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
            {
                SpellId = Fireball, CasterLevel = 10, MetaMagic = meta | extra, Target = goblin.Id, TargetLocation = goblin.Location, ClassType = Wizard, SpellLevel = 3,
            });
            Run(fx, saveAfter);

            var text = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(w, out var lost).ToJsonString();
            var restored = OpenWinter.Game.SaveGames.WorldSnapshot.Apply(gx.Server.World, (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(text)!);
            Assert.Empty(lost);
            Assert.Empty(restored.Warnings);
            var hits = new List<int>();
            uint watched = kind == "chain" ? second.Id : goblin.Id;
            void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target.Id == watched && target == gx.Server.World.Get(watched)) hits.AddRange(by.Keys); }
            HitPoints.Damaged += Hit;
            try
            {
                if (kind == "glyph") gx.Server.World.Scripts!.Run("zz_boom", gx.Server.World.Module.Locals.Objects["zz_g"]);
                Run(gx, 20);
            }
            finally { HitPoints.Damaged -= Hit; }
            Assert.True(hits.Count >= (kind == "cloud" ? 6 : kind is "delayed" or "glyph" ? 2 : 1), $"{meta}: {hits.Count}");
            Assert.All(hits, h => Assert.Equal(type, h));
        }
    }

    /// <summary>PRC8's scripts write the energy type and caster level on the area of effect after making it (Wall of Fire, Delayed Blast Fireball).</summary>
    [DataFact]
    public void AnAreaOfEffectIsEnteredAfterTheScriptThatMadeItIsDone()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        void Script(string name, string source)
        {
            var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, w.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
        }
        Script("zz_in", "void main() { SetLocalInt(GetModule(), \"zz_seen\", 1 + GetLocalInt(OBJECT_SELF, \"zz_type\")); }");
        Script("zz_make", "void main() { location l = GetLocation(OBJECT_SELF); ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"zz_in\", \"****\", \"****\"), l, 12.0); "
            + "SetLocalInt(GetNearestObjectToLocation(OBJECT_TYPE_AREA_OF_EFFECT, l), \"zz_type\", 256); }");
        w.Scripts!.Run("zz_make", pc.Id);
        fx.Server.Tick(1f / GameServer.TickRate);
        Assert.Equal(257, w.Module.Locals.Ints["zz_seen"]);
    }

    [DataFact]
    public void EnergySubstitutionReachesDamageTheSpellsScriptDelays()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var spells = w.System<SpellSystem>();
        void Script(string name, string source)
        {
            var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, w.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
        }
        const string later = """
            void Later(object t, int n)
            {
                effect e = EffectDamage(8 + n, DAMAGE_TYPE_FIRE);
                SetLocalInt(OBJECT_SELF, "effectspell", GetEffectSpellId(e));
                ApplyEffectToObject(DURATION_TYPE_INSTANT, e, t);
                if (n > 0) DelayCommand(7.0, Later(t, n - 1));
            }
            """;
        string script = SpellTable.ImpactScript(w, Fireball);
        Script(script, later + "void main() { object t = GetSpellTargetObject(); DelayCommand(1.0, Later(t, 2)); AssignCommand(OBJECT_SELF, Later(t, 0)); ActionDoCommand(Later(t, 0)); }");
        Script("zz_other", later + "void main() { DelayCommand(1.0, Later(GetLocalObject(OBJECT_SELF, \"t\"), 0)); }");
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
        goblin.IsImmortal = true; pc.Plot = true;
        pc.Locals.Objects["t"] = goblin.Id;
        var hits = new List<int>();
        void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target == goblin) hits.AddRange(by.Keys); }
        void Run(double seconds) { for (int i = 0; i < seconds * GameServer.TickRate; i++) fx.Server.Tick(1f / GameServer.TickRate); }
        void Cast(int meta) => spells.RunImpact(pc, new SpellCastInfo
        {
            SpellId = Fireball, CasterLevel = 10, MetaMagic = meta, Target = goblin.Id, TargetLocation = goblin.Location, ClassType = Wizard, SpellLevel = 3,
        });
        HitPoints.Damaged += Hit;
        try
        {
            Cast(0);
            Run(18);
            Assert.Equal([256, 256, 256, 256, 256], hits);                                    // two at once, three one after the other
            hits.Clear();
            Cast(ForkMetaMagic.EnergyMeta(1) | Empower);
            Run(18);
            Assert.Equal([16, 16, 16, 16, 16], hits);
            Assert.Equal(-1, pc.Locals.Ints["effectspell"]);                                  // as before: a delayed command is in no spell event
            hits.Clear();
            Cast(ForkMetaMagic.EnergyMeta(1));                                                // what else the caster's scripts do meanwhile is left alone
            w.Scripts!.Run("zz_other", pc.Id);
            Run(1.5);
            Assert.Equal(1, hits.Count(h => h == 256));
            Assert.Equal(3, hits.Count(h => h == 16));
            hits.Clear();
            Cast(0);                                                                          // and so is the next cast, without it
            Run(1.5);
            Assert.Equal([256, 256, 256], hits);
            hits.Clear();
            Run(18);
            hits.Clear();
            var second = w.Creatures.FromBlueprint("nw_goblina")!;                            // a chained spell's arcs change too
            w.AddToArea(second, pc.Area!, goblin.Position + new Vector3(2, 0, 0), 0);
            second.IsImmortal = true;
            Script(script, later + "void main() { object t = GetSpellTargetObject(); ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(8, DAMAGE_TYPE_FIRE), t); DelayCommand(1.0, Later(t, 0)); }");
            foreach (var (meta, type) in new[] { (0, 256), (ForkMetaMagic.EnergyMeta(1), 16) })
            {
                var arc = new List<int>();
                void Arc(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target == second) arc.AddRange(by.Keys); }
                HitPoints.Damaged += Arc;
                try { Cast(meta | ForkMetaMagic.Chain); Run(4); }
                finally { HitPoints.Damaged -= Arc; }
                Assert.Equal([type, type], arc);
                Run(12);
            }
        }
        finally { HitPoints.Damaged -= Hit; }
    }

    /// <summary>What a spell leaves behind keeps the engine's share of Empower, however late, through a saved game too.</summary>
    [DataTheory]
    [InlineData("delayed", -1)]
    [InlineData("delayed", 13)]
    [InlineData("cloud", -1)]
    [InlineData("cloud", 20)]
    [InlineData("glyph", -1)]
    [InlineData("glyph", 1)]
    [InlineData("heal", -1)]
    public void EmpowerLastsAsLongAsWhatTheSpellLeavesBehind(string kind, double saveAfter)
    {
        const string hurt = "void Hurt(object t) { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(120, DAMAGE_TYPE_MAGICAL), t); } ";
        string main = kind switch
        {
            "cloud" => "void main() { ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"****\", \"zz_hb\", \"****\"), GetSpellTargetLocation(), 45.0); }",
            "glyph" => "void main() { object g = CreateObject(OBJECT_TYPE_PLACEABLE, \"plc_chest1\", GetSpellTargetLocation()); SetLocalObject(GetModule(), \"zz_g\", g); }",
            "heal" => "void main() { object t = GetSpellTargetObject(); DelayCommand(15.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectHeal(120), t)); }",
            _ => hurt + "void main() { object t = GetSpellTargetObject(); DelayCommand(15.0, Hurt(t)); effect e = EffectDamage(120, DAMAGE_TYPE_MAGICAL); DelayCommand(15.0, ApplyEffectToObject(DURATION_TYPE_INSTANT, e, t)); }",
        };
        foreach (bool empower in new[] { true, false })
        {
            var (fx, pc, w) = Setup(); using var _ = fx;
            using var gx = new ModuleTransitionTests.Fixture();
            foreach (var world in new[] { w, gx.Server.World })
                foreach (var (name, source) in new[]
                {
                    (SpellTable.ImpactScript(w, Fireball), main),
                    ("zz_hb", hurt + "void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); Hurt(t); DelayCommand(0.1, Hurt(t)); }"),
                    ("zz_boom", hurt + "void main() { Hurt(GetLocalObject(GetModule(), \"zz_t\")); }"),
                })
                {
                    var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, world.Scripts!.Definitions, _ => null, out var error);
                    Assert.True(code != null, error);
                    world.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
                }
            var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
            goblin.IsImmortal = true; pc.Plot = true;
            CreatureRules.EnsureInit(w, goblin);
            goblin.BaseHitPoints = 1000;
            CreatureRules.SyncHitPoints(w, goblin);
            goblin.CurrentHitPoints = 100;
            w.Module.Locals.Objects["zz_t"] = goblin.Id;
            static void Run(ModuleTransitionTests.Fixture f, double seconds) { for (int i = 0; i < seconds * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate); }
            void Cast(int meta) => w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
            {
                SpellId = Fireball, CasterLevel = 10, MetaMagic = meta, Target = goblin.Id, TargetLocation = goblin.Location, ClassType = Wizard, SpellLevel = 3,
            });
            var hits = new List<int>();
            void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target.Id == goblin.Id && (target == w.Get(goblin.Id) || target == gx.Server.World.Get(goblin.Id))) hits.Add(total); }
            var (last, at) = (w, fx);
            HitPoints.Damaged += Hit;
            try
            {
                Cast(empower ? Empower | Maximize : Maximize);                                // both on one spell: the script maximizes, the engine empowers
                if (kind == "cloud" && saveAfter < 0)
                {
                    Run(fx, 1);
                    Cast(empower ? Maximize : Empower | Maximize);                            // a second cloud, cast otherwise, changes nothing for the first
                    foreach (var later in w.AllObjects.OfType<AreaOfEffect>().OrderBy(o => o.Id).Skip(1).ToList()) w.Destroy(later);
                }
                if (saveAfter >= 0)
                {
                    Run(fx, saveAfter);
                    var text = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(w, out var lost).ToJsonString();
                    var restored = OpenWinter.Game.SaveGames.WorldSnapshot.Apply(gx.Server.World, (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(text)!);
                    Assert.Empty(lost);
                    Assert.Empty(restored.Warnings);
                    (last, at) = (gx.Server.World, gx);
                    hits.Clear();
                }
                Run(at, kind is "glyph" or "cloud" ? 14 : 16);
                if (kind == "cloud") Run(at, 13);
                if (kind == "glyph") { last.Scripts!.Run("zz_boom", last.Module.Locals.Objects["zz_g"]); Run(at, 1); }
            }
            finally { HitPoints.Damaged -= Hit; }
            if (kind == "heal")
            {
                int healed = ((Creature)last.Get(goblin.Id)!).CurrentHitPoints - 100;
                Assert.InRange(healed, empower ? 125 : 120, empower ? 180 : 120);
                continue;
            }
            Assert.True(hits.Count >= (kind == "glyph" ? 1 : 2), $"{hits.Count}");
            Assert.All(hits, h => Assert.InRange(h, empower ? 125 : 120, empower ? 180 : 120));
        }
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChainedSpellHalvesWhatItsScriptDelays(bool saved)
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        using var gx = new ModuleTransitionTests.Fixture();
        foreach (var world in new[] { w, gx.Server.World })
        {
            const string source = "void Hurt(object t, int n) { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(n, DAMAGE_TYPE_MAGICAL), t); } "
                + "void main() { object t = GetSpellTargetObject(); Hurt(t, 40); DelayCommand(0.5, Hurt(t, 80)); DelayCommand(15.0, Hurt(t, 120)); }";
            string name = SpellTable.ImpactScript(w, Fireball);
            var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, world.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            world.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
        }
        var first = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(first, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
        var second = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(second, pc.Area!, first.Position + new Vector3(2, 0, 0), 0);
        first.IsImmortal = second.IsImmortal = true; pc.Plot = true;
        var one = new List<int>(); var two = new List<int>();
        void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { bool here = target == w.Get(target.Id) || target == gx.Server.World.Get(target.Id); if (here && target.Id == first.Id) one.Add(total); if (here && target.Id == second.Id) two.Add(total); }
        HitPoints.Damaged += Hit;
        try
        {
            w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
            {
                SpellId = Fireball, CasterLevel = 10, MetaMagic = ForkMetaMagic.Chain, Target = first.Id, TargetLocation = first.Location, ClassType = Wizard, SpellLevel = 3,
            });
            var at = fx;
            for (int i = 0; i < 5 * GameServer.TickRate; i++) fx.Server.Tick(1f / GameServer.TickRate);
            if (saved)
            {
                var text = OpenWinter.Game.SaveGames.WorldSnapshot.Capture(w, out var lost).ToJsonString();
                var restored = OpenWinter.Game.SaveGames.WorldSnapshot.Apply(gx.Server.World, (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(text)!);
                Assert.Empty(lost);
                Assert.Empty(restored.Warnings);
                at = gx;
            }
            for (int i = 0; i < 15 * GameServer.TickRate; i++) at.Server.Tick(1f / GameServer.TickRate);
        }
        finally { HitPoints.Damaged -= Hit; }
        Assert.Equal([40, 80, 120], one);
        Assert.True(two.SequenceEqual([20, 40, 60]) || two.SequenceEqual([10, 20, 30]), string.Join(",", two));   // one save for the whole spell
    }

    [DataFact]
    public void AnAreaOfEffectsDescriptorIsTheSubstitutedEnergy()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var source = new MemorySource("aoedescriptor");
        source.Set(ResKey.Of("fork_magic", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n   Feat Kind Descriptor Bonus\n0  27620 SAVE 0x8 -9\n"));   // cold
        source.Set(ResKey.Of("prc_spells", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n   Descriptor\n" + string.Concat(Enumerable.Range(0, Fireball + 1).Select(i => $"{i}  {(i == Fireball ? "0x400" : "0x0")}\n"))));
        SparseRows.Densify(source);
        w.Resources.AddFirst(source);
        void Script(string name, string text)
        {
            var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(text, name, w.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
        }
        Script(SpellTable.ImpactScript(w, Fireball), "void main() { ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_FOGACID, \"****\", \"zz_hb\", \"****\"), GetSpellTargetLocation(), 20.0); }");
        // 12 or better on the die, or only a 20 when the cold row counts.
        Script("zz_hb", "void main() { object t = GetLocalObject(GetModule(), \"zz_t\"); int i; int n; for (i = 0; i < 200; i++) if (ReflexSave(t, GetReflexSavingThrow(t) + 12, SAVING_THROW_TYPE_NONE, OBJECT_SELF)) n++; SetLocalInt(GetModule(), \"zz_n\", n); }");
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
        goblin.IsImmortal = true; goblin.Feats.Add(FocusFeat); pc.Plot = true;
        w.Module.Locals.Objects["zz_t"] = goblin.Id;
        int Saves(int meta)
        {
            w.Module.Locals.Ints["zz_n"] = -1;
            w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
            {
                SpellId = Fireball, CasterLevel = 10, MetaMagic = meta, Target = goblin.Id, TargetLocation = goblin.Location, ClassType = Wizard, SpellLevel = 3,
            });
            for (int i = 0; i < 7 * GameServer.TickRate; i++) fx.Server.Tick(1f / GameServer.TickRate);
            foreach (var aoe in w.AllObjects.OfType<AreaOfEffect>().ToList()) w.Destroy(aoe);
            return w.Module.Locals.Ints["zz_n"];
        }
        Assert.InRange(Saves(0), 55, 130);
        Assert.InRange(Saves(ForkMetaMagic.EnergyMeta(2)), 0, 40);
        Assert.InRange(Saves(ForkMetaMagic.EnergyMeta(1)), 55, 130);
    }

    static void RayTable(World w, string rows)
    {
        var source = new MemorySource("rays");
        source.Set(ResKey.Of("fork_rays", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n   Spell Count From Every Max Touch Script Interval\n" + rows));
        SparseRows.Densify(source);
        w.Resources.AddFirst(source);
    }

    static void RayScript(World w, string name, string text)
    {
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(text, name, w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
    }

    /// <summary>A ray spell fires as many rays as its level gives (Split Ray one more, at another), each its own run and its own touch attack.</summary>
    [DataTheory]
    [InlineData(5, 0, 1, 0)]
    [InlineData(10, 0, 2, 0)]
    [InlineData(20, 0, 3, 0)]
    [InlineData(5, ForkMetaMagic.SplitRay, 1, 1)]
    [InlineData(20, ForkMetaMagic.SplitRay, 3, 1)]
    [InlineData(10, ForkMetaMagic.Twin, 4, 0)]
    [InlineData(10, ForkMetaMagic.Twin | ForkMetaMagic.SplitRay, 4, 2)]
    public void ARaySpellFiresOneRayAtATime(int level, int meta, int atFirst, int atOther)
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        RayTable(w, $"0  {Fireball} **** 3 4 3 **** zz_ray ****\n");
        const string count = "void main() { object t = GetSpellTargetObject(); string s = \"AttackHasHit_\" + ObjectToString(t); if (GetLocalInt(OBJECT_SELF, s)) SetLocalInt(OBJECT_SELF, \"zz_stale\", 1); SetLocalInt(OBJECT_SELF, s, 1); SetLocalInt(t, \"zz_NAME\", GetLocalInt(t, \"zz_NAME\") + 1); }";
        RayScript(w, "zz_ray", count.Replace("NAME", "rays"));
        RayScript(w, SpellTable.ImpactScript(w, Fireball), count.Replace("NAME", "whole"));
        var first = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(first, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
        var other = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(other, pc.Area!, first.Position + new Vector3(2, 0, 0), 0);
        void Cast() => w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
        {
            SpellId = Fireball, CasterLevel = level, MetaMagic = meta, Target = first.Id, TargetLocation = first.Location, ClassType = Wizard, SpellLevel = 3,
        });
        Cast();
        Assert.Equal((atFirst, atOther), (first.Locals.Ints.GetValueOrDefault("zz_rays"), other.Locals.Ints.GetValueOrDefault("zz_rays")));
        Assert.Equal(0, first.Locals.Ints.GetValueOrDefault("zz_whole"));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault("zz_stale"));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Cast();
        Assert.Equal((atFirst, 1), (first.Locals.Ints.GetValueOrDefault("zz_rays"), first.Locals.Ints.GetValueOrDefault("zz_whole")));
    }

    /// <summary>A caster who named the targets (PnP): ray n goes to the n-th listed one, or to the first where the list ran out or the one named is more than 30 feet from it.</summary>
    [DataFact]
    public void ARaySpellFiresItsLaterRaysAtTheTargetsTheCasterNamed()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        RayTable(w, $"0  {Fireball} **** 3 4 3 **** zz_ray ****\n");
        RayScript(w, "zz_ray", "void main() { object t = GetSpellTargetObject(); SetLocalInt(t, \"zz_rays\", GetLocalInt(t, \"zz_rays\") + 1); }");
        GameObject Goblin(float x)
        {
            var g = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(g, pc.Area!, pc.Position + new Vector3(6 + x, 0, 0), 0);
            return g;
        }
        var first = Goblin(0); var near = Goblin(2); var next = Goblin(4); var far = Goblin(15);
        int Rays(GameObject g) => g.Locals.Ints.GetValueOrDefault("zz_rays");
        void Cast(params uint[]? named)
        {
            foreach (var g in new[] { first, near, next, far }) g.Locals.Ints.Remove("zz_rays");
            w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
            {
                SpellId = Fireball, CasterLevel = 20, Target = first.Id, TargetLocation = first.Location, ClassType = Wizard, SpellLevel = 3,
                ExtraTargets = named?.ToList(),
            });
        }
        Cast(near.Id, next.Id);
        Assert.Equal(new[] { 1, 1, 1, 0 }, new[] { Rays(first), Rays(near), Rays(next), Rays(far) });
        Cast(near.Id);                                                            // Esc for the last: the first target takes it
        Assert.Equal(new[] { 2, 1, 0, 0 }, new[] { Rays(first), Rays(near), Rays(next), Rays(far) });
        Cast(far.Id, next.Id);                                                    // 49 feet away: back to the first target
        Assert.Equal(new[] { 2, 0, 1, 0 }, new[] { Rays(first), Rays(near), Rays(next), Rays(far) });
        Cast(null);                                                               // no list: all at the target
        Assert.Equal(3, Rays(first));
    }

    [DataFact]
    public void ARaySpellWhoseScriptRollsNoTouchAttackGetsOneAndOneARoundComesOneARound()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        RayTable(w, $"0  {Fireball} **** **** **** 1 ENGINE **** ****\n1  {MageArmor} **** 2 2 99 **** zz_ray 6.0\n");
        string own = SpellTable.ImpactScript(w, Fireball);
        RayScript(w, own, "void main() { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(10, DAMAGE_TYPE_MAGICAL), GetSpellTargetObject()); }");
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(6, 0, 0), 0);
        goblin.BaseHitPoints = goblin.MaxHitPoints = goblin.CurrentHitPoints = 9000;
        goblin.IsImmortal = true;
        var hits = new List<int>();
        void Hit(GameObject target, uint source, IReadOnlyDictionary<int, int> by, int total) { if (target == goblin) hits.Add(total); }
        void Cast(int level = 10, int spell = Fireball) => w.System<SpellSystem>().RunImpact(pc, new SpellCastInfo
        {
            SpellId = spell, CasterLevel = level, Target = goblin.Id, TargetLocation = goblin.Location, ClassType = Wizard, SpellLevel = 3,
        });
        HitPoints.Damaged += Hit;
        try
        {
            for (int i = 0; i < 400; i++) Cast();
            Assert.InRange(hits.Count, 100, 399);                                 // a 1 always misses
            Assert.Subset(new HashSet<int> { 10, 20 }, hits.ToHashSet());
            Assert.Contains(20, hits);                                            // a critical hit
            for (int i = 0; i < 10; i++) fx.Server.Tick(1f / GameServer.TickRate);
            Assert.Equal(Fireball, goblin.LastSpellCastAt);                       // whoever is missed knows
            // A hit a script has already rolled counts.
            hits.Clear();
            pc.Locals.Ints["AttackHasHit"] = 1;
            for (int i = 0; i < 50; i++) Cast();
            Assert.Equal(50, hits.Count(h => h == 10));
            pc.Locals.Ints.Remove("AttackHasHit");
            // One ray a round.
            RayScript(w, "zz_ray", "void main() { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(7, DAMAGE_TYPE_MAGICAL), GetSpellTargetObject()); }");
            hits.Clear();
            pc.Plot = true;
            Cast(6, MageArmor);
            Assert.Equal(1, hits.Count(h => h == 7));
            for (int i = 0; i < 20 * GameServer.TickRate; i++) fx.Server.Tick(1f / GameServer.TickRate);
            Assert.Equal(3, hits.Count(h => h == 7));
        }
        finally { HitPoints.Damaged -= Hit; }
    }

    [DataFact]
    public void ADelayedSpellGoesOffLaterUnlessDispelledOrOutOfRange()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        void Run(float seconds) { for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++) fx.Server.Tick(1f / GameServer.TickRate); }
        bool Armoured() => pc.Effects.Any(e => e.SpellId == MageArmor && !e.Tag.StartsWith("ZH_DELAY"));
        SpellCastInfo Info(int spell, Creature target) => new()
        {
            SpellId = spell, CasterLevel = 5, MetaMagic = ForkMetaMagic.DelayMeta(1), Target = target.Id, TargetLocation = target.Location,
            ClassType = NwRules.ClassInvalid, SpellLevel = 1,
        };
        var spells = w.System<SpellSystem>();
        spells.RunImpact(pc, Info(MageArmor, pc));
        Assert.Contains(pc.Effects, e => e.Tag.StartsWith("ZH_DELAY"));                       // it shows, and can be dispelled
        Run(2);
        Assert.False(Armoured());
        Run(6);
        Assert.True(Armoured());
        Assert.DoesNotContain(pc.Effects, e => e.Tag.StartsWith("ZH_DELAY"));

        w.System<EffectSystem>().RemoveWhere(pc, e => e.SpellId == MageArmor);
        var stacked = Info(MageArmor, pc);
        stacked.MetaMagic |= Extend;                                                          // stacked with another metamagic it still waits
        spells.RunImpact(pc, stacked);
        Run(2);
        Assert.False(Armoured());
        Run(6);
        Assert.True(Armoured());
        w.System<EffectSystem>().RemoveWhere(pc, e => e.SpellId == MageArmor);
        spells.RunImpact(pc, Info(MageArmor, pc));
        w.System<EffectSystem>().RemoveWhere(pc, e => e.Tag.StartsWith("ZH_DELAY"));          // what Dispel Magic does
        Run(8);
        Assert.False(Armoured());

        int ray = Enumerable.Range(0, 400).First(r => SpellTable.Exists(w, r) && SpellTable.Get(w, r, "Range") == "S" && SpellTable.Hostile(w, r));
        var goblin = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(goblin, pc.Area!, pc.Position + new Vector3(2, 0, 0), 0);
        goblin.Plot = true;
        spells.RunImpact(pc, Info(ray, goblin));
        goblin.Position = pc.Position + new Vector3(30, 0, 0);                                 // out of a short spell's range
        Run(8);
        Assert.DoesNotContain(goblin.Effects, e => e.SpellId == ray);
    }
}
