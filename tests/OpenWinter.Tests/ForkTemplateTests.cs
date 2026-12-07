using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 332: templates on creatures (fork_template), their effects, feats, type and level adjustment.</summary>
public class ForkTemplateTests
{
    const int Darkvision = 228, Alertness = 0, Outsider = 20;

    static readonly string Table =
        "  Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow\n" +
        $"0 Celestial **** **** 2 1 **** **** Fiendish 4 0 0 0 0 0 1 5 magic fire:10;cold:10 disease 5 1 {Darkvision};{Alertness} {Outsider} ****\n" +
        "1 Fiendish **** **** 2 1 **** **** Celestial 0 0 0 0 0 -2 0 0 **** **** **** **** **** **** **** 1\n" +
        "2 DragonOnly **** **** 3 1 **** Dragon **** 0 0 0 0 0 0 0 0 **** **** **** **** **** **** **** ****\n" +
        "3 Acquired Holy_one **** 1 2 **** **** **** 0 0 0 0 0 0 0 0 **** **** **** **** **** **** **** **** **** ****\n";

    // PRC8's templates.2da, its rows 0 and 1, the second with level adjustment 2
    const string PrcTable = "  LABEL LA\n0 Other 1\n1 Fiendish 2\n";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string? table = null)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Templated");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("templates332");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes(table ?? "2DA V2.0\n\n" + Table));
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("templates", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + PrcTable));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    static int Tagged(Creature c, string label) => c.Effects.Count(e => e.Tag == ForkTemplates.EffectTagPrefix + label.ToUpperInvariant());

    [DataFact]
    public void ATemplateGivesItsEffectsFeatsTypeAndLevelAdjustmentAndTakesThemBack()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        if (!pc.Feats.Contains(Alertness)) pc.Feats.Add(Alertness);              // a feat it had before stays
        pc.Feats.Remove(Darkvision);
        int ownType = pc.Locals.Ints.GetValueOrDefault(ForkCreatureType.Local);
        int prcBefore = ForkTemplates.ReadPrc(w, pc);

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "celestial"));
        Assert.True(ForkTemplates.Has(pc, "Celestial"));
        Assert.Equal("Celestial", pc.Locals.Strings[ForkTemplates.ListLocal]);
        // Str +4, natural armour, DR 5/magic, fire and cold 10, disease, SR 5 + 1 per Hit Die
        Assert.Equal(7, Tagged(pc, "Celestial"));
        Assert.Equal(4, ForkTemplates.AbilityBonus(w, pc, NwRules.AbilityStr));   // the sheet counts it as the character's own (white)
        var k = EffectConstants.Of(w);
        var sr = pc.Effects.Single(e => e.Tag == "OW_TEMPLATE_CELESTIAL" && e.Type == k["EFFECT_TYPE_SPELL_RESISTANCE_INCREASE"]);
        Assert.Equal(5 + Math.Max(1, pc.TotalLevel), sr.Ints[0]);
        Assert.Contains(Darkvision, pc.Feats);
        Assert.Equal(Outsider, pc.Locals.Ints[ForkCreatureType.Local]);
        Assert.Equal(2, ForkTemplates.TemplateLA(w, pc));
        Assert.Equal(ForkLevelAdjustment.Of(w, pc) + 2, ForkTemplates.TotalLA(w, pc));
        Assert.Equal(prcBefore + 2, ForkTemplates.ReadPrc(w, pc));               // PRC's experience counts it

        Assert.Equal(ForkTemplates.AlreadyHas, ForkTemplates.Apply(w, pc, "Celestial"));
        Assert.Equal(ForkTemplates.Excluded, ForkTemplates.Apply(w, pc, "Fiendish"));
        Assert.Equal(ForkTemplates.WrongRace, ForkTemplates.Apply(w, pc, "DragonOnly"));
        Assert.Equal(ForkTemplates.NoSuchTemplate, ForkTemplates.Apply(w, pc, "Nothing"));

        // an effect lost (death, a dispel that shouldn't have) comes back
        var lost = pc.Effects.First(e => e.Tag == "OW_TEMPLATE_CELESTIAL");
        w.System<EffectSystem>().RemoveOnly(pc, lost);
        ForkTemplates.Refresh(w, pc);
        Assert.Equal(7, Tagged(pc, "Celestial"));

        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Celestial"));
        Assert.Equal(0, Tagged(pc, "Celestial"));
        Assert.Equal(0, ForkTemplates.AbilityBonus(w, pc, NwRules.AbilityStr));
        Assert.DoesNotContain(Darkvision, pc.Feats);
        Assert.Contains(Alertness, pc.Feats);
        Assert.Equal(ownType, pc.Locals.Ints.GetValueOrDefault(ForkCreatureType.Local));
        Assert.False(pc.Locals.Strings.ContainsKey(ForkTemplates.ListLocal));
        Assert.Equal(prcBefore, ForkTemplates.ReadPrc(w, pc));
        Assert.Equal(0, ForkTemplates.Remove(w, pc, "Celestial"));

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Fiendish"));    // now it may
        Assert.Equal(1, Tagged(pc, "Fiendish"));                                   // Cha -2

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(ForkTemplates.Classic, ForkTemplates.Apply(w, pc, "Celestial"));
    }

    [DataFact]
    public void AnNpcKeepsPrcsLevelAdjustmentInALocal()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var npc = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(npc, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        npc.Locals.Ints[ForkTemplates.PrcLaName] = 1;                             // one of PRC's own templates
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, npc, "Celestial"));
        Assert.Equal(3, npc.Locals.Ints[ForkTemplates.PrcLaName]);
        ForkTemplates.Remove(w, npc, "Celestial");
        Assert.Equal(1, npc.Locals.Ints[ForkTemplates.PrcLaName]);
    }

    /// <summary>F8-75: the creation screen hears, per inherited template, whether the race chosen may take it (Types too), and dims the rest.</summary>
    [DataFact]
    public void TheCreationScreenHearsWhichTemplatesTheRaceMayTake()
    {
        var (f, w, _) = Setup(); using var fx = f;
        string Ask(int race) => System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Progression.ChargenRequests.PrcTemplates(w,
            System.Text.Json.JsonDocument.Parse($"{{\"character\":{{\"race\":{race}}}}}").RootElement));
        var human = System.Text.Json.JsonDocument.Parse(Ask(6)).RootElement;
        Assert.False(human.GetProperty("classic").GetBoolean());
        var take = human.GetProperty("templates").EnumerateArray().ToDictionary(t => t.GetProperty("label").GetString()!, t => t.GetProperty("canTake").GetBoolean());
        Assert.Equal(new[] { "Celestial", "Fiendish", "DragonOnly" }, take.Keys);   // inherited ones only
        Assert.True(take["Celestial"]);
        Assert.False(take["DragonOnly"]);                                            // a human isn't a dragon
    }

    [DataFact]
    public void CharacterCreationAsksWhichTemplatesTheCharacterMayTake()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(new[] { "Celestial", "Fiendish" }, ForkTemplates.Available(w, pc, 1));   // DragonOnly: not its type
        Assert.Equal(new[] { "Celestial", "Fiendish", "Acquired" }, ForkTemplates.Available(w, pc));
        Assert.Equal("Holy one", ForkTemplates.Name(w, ForkTemplates.Row(w, "acquired")));
        Assert.Equal(1, ForkTemplates.LA(w, ForkTemplates.Row(w, "Acquired")));
        ForkTemplates.Apply(w, pc, "Celestial");
        Assert.Equal(new[] { "Acquired" }, ForkTemplates.Available(w, pc));                   // has one, the other excluded

        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.Prc;    // the module wants PRC8's templates
        Assert.Empty(ForkTemplates.Available(w, pc));
        Assert.Equal(ForkTemplates.Classic, ForkTemplates.Apply(w, pc, "Acquired"));
    }

    [DataFact]
    public void ACharacterWithPrcsTemplateHasItMovedToTheEngines()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        int la = ForkTemplates.ReadPrc(w, pc);
        ForkTemplates.WritePrc(w, pc, "template_1", 1);                                      // PRC's fiendish, LA 2
        ForkTemplates.WritePrc(w, pc, ForkTemplates.PrcLaName, la + 2);
        ForkTemplates.WritePrc(w, pc, "template_0", 1);                                      // one fork_template doesn't name
        ForkTemplates.MovePrc(w, pc);
        Assert.True(ForkTemplates.Has(pc, "Fiendish"));
        Assert.Equal(0, ForkTemplates.ReadPrc(w, pc, "template_1"));                          // PRC no longer keeps it
        Assert.Equal(1, ForkTemplates.ReadPrc(w, pc, "template_0"));
        Assert.Equal(la + 2, ForkTemplates.ReadPrc(w, pc));                                    // its LA counted once, now ours
        Assert.Equal(1, pc.Locals.Ints[ForkTemplates.MovedLocal]);
        ForkTemplates.WritePrc(w, pc, "template_1", 1);
        for (int i = 0; i < 4 * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.Equal(1, ForkTemplates.ReadPrc(w, pc, "template_1"));                          // once a character
    }

    [Fact]
    public void AnAmountMayGrowWithHitDice()
    {
        Assert.Equal(5, ForkTemplates.Banded("5", 1));
        Assert.Equal(0, ForkTemplates.Banded("5@4,10@12", 3));
        Assert.Equal(5, ForkTemplates.Banded("5@4,10@12", 11));
        Assert.Equal(10, ForkTemplates.Banded("5@4,10@12", 12));
        Assert.Equal(10, ForkTemplates.Banded("5＠4,10＠12", 20));
        Assert.Equal(0, ForkTemplates.Banded("", 20));
    }

    [DataFact]
    public void EnergyImmunityBandsAndASpellResistanceCap()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label LA Kind DR DRBypass Resist Immune SR SRPerHD SRMax\n" +
            "0 Dragonish 3 1 5@1,10@50 magic cold:5@1,10@50 fire;sleep 10 1 12\n");
        using var fx = f;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Dragonish"));
        var k = EffectConstants.Of(w);
        var mine = pc.Effects.Where(e => e.Tag == "OW_TEMPLATE_DRAGONISH").ToList();
        Assert.Contains(mine, e => e.Type == k["EFFECT_TYPE_DAMAGE_IMMUNITY_INCREASE"] && e.Ints[0] == k["DAMAGE_TYPE_FIRE"] && e.Ints[1] == 100);
        Assert.Contains(mine, e => e.Type == k["EFFECT_TYPE_IMMUNITY"] && e.Ints[0] == k["IMMUNITY_TYPE_SLEEP"]);
        Assert.Contains(mine, e => e.Type == k["EFFECT_TYPE_DAMAGE_RESISTANCE"] && e.Ints[1] == 5);
        Assert.Equal(Math.Min(12, 10 + Math.Max(1, pc.TotalLevel)),
            mine.Single(e => e.Type == k["EFFECT_TYPE_SPELL_RESISTANCE_INCREASE"]).Ints[0]);
    }

    [DataFact]
    public void ScriptsHearATemplateComeAndGoAndItsLooksAreWorn()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label LA Kind Vfx\n0 Vampire 8 2 EYES_RED_FLAME;500\n");
        using var fx = f;
        ForkCombatApiTests.Script(w, "t_tpl", "void main() { object m = GetModule(); NWNXCall(\"NWNX_Events\", \"GetCurrentEvent\"); string e = NWNXPopString(); " +
            "NWNXPushString(\"TEMPLATE\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); string t = NWNXPopString(); " +
            "NWNXPushString(\"ADDED\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); string a = NWNXPopString(); " +
            "SetLocalString(m, \"log\", GetLocalString(m, \"log\") + e + \":\" + t + \":\" + a + \";\"); " +
            "if (GetLocalInt(m, \"block\") && e == \"OW_ON_TEMPLATE_BEFORE\") NWNXCall(\"NWNX_Events\", \"SkipEvent\"); }");
        var reg = w.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        foreach (string e in new[] { "OW_ON_TEMPLATE_BEFORE", "OW_ON_TEMPLATE_AFTER" })
        {
            reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_tpl"));
            reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(e));
            Assert.True(reg.Call("Events", "SubscribeEvent"));
        }
        var m = w.Module.Locals;

        pc.AppearanceType = 1; pc.Gender = 1;                                    // a female elf
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "vampire"));
        Assert.Equal("OW_ON_TEMPLATE_BEFORE:Vampire:1;OW_ON_TEMPLATE_AFTER:Vampire:1;", m.Strings["log"]);
        var k = EffectConstants.Of(w);
        var looks = pc.Effects.Where(e => e.Tag == "OW_TEMPLATE_VAMPIRE" && e.Type == k.VisualEffect).Select(e => e.Ints[0]).OrderBy(v => v).ToList();
        Assert.Equal(new[] { k["VFX_EYES_RED_FLAME_ELF_FEMALE"], 500 }.OrderBy(v => v), looks);

        m.Strings["log"] = "";
        m.Ints["block"] = 1;                                                     // a script may refuse the change
        Assert.Equal(0, ForkTemplates.Remove(w, pc, "Vampire"));
        Assert.True(ForkTemplates.Has(pc, "Vampire"));
        m.Ints["block"] = 0;
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Vampire"));
        Assert.Equal("OW_ON_TEMPLATE_BEFORE:Vampire:0;OW_ON_TEMPLATE_BEFORE:Vampire:0;OW_ON_TEMPLATE_AFTER:Vampire:0;", m.Strings["log"]);
        Assert.DoesNotContain(pc.Effects, e => e.Tag == "OW_TEMPLATE_VAMPIRE");
        m.Ints["block"] = 1;
        Assert.Equal(ForkTemplates.Skipped, ForkTemplates.Apply(w, pc, "Vampire"));

        pc.AppearanceType = 4; pc.Gender = 0;                                    // a half-elf wears the human's
        Assert.Equal(k["VFX_EYES_RED_FLAME_HUMAN_MALE"], ForkTemplates.Visual(w, k, pc, "EYES_RED_FLAME"));
        pc.AppearanceType = 6;                                                   // no human yellow-eyes row of its own name: stem only
        Assert.Equal(k["VFX_EYES_YEL_HUMAN_MALE"], ForkTemplates.Visual(w, k, pc, "eyes yel"));
        Assert.Equal(0, ForkTemplates.Visual(w, k, pc, "NO_SUCH_LOOK"));
    }

    [DataFact]
    public void ALookFromAPacksOwnVisualEffectsRowIsFoundByItsLabel()
    {
        var (f, w, pc) = Setup();
        using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("fangs338");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("visualeffects", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n  Label Type_FD\n" + "0 VFX_A F\n1 VFX_B F\n2 VFX_C F\n3 VFX_ZH_FANGS_ELF_FEMALE F\n4 VFX_ZH_FANGS_HUMAN_MALE F\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var k = EffectConstants.Of(w);
        pc.AppearanceType = 1; pc.Gender = 1;
        Assert.Equal(3, ForkTemplates.Visual(w, k, pc, "ZH_FANGS"));
        pc.AppearanceType = 4; pc.Gender = 0;                                    // a half-elf: the human's
        Assert.Equal(4, ForkTemplates.Visual(w, k, pc, "ZH_FANGS"));
    }

    [DataFact]
    public void TheModulesSkinScriptRunsAfterATemplateChanges()
    {
        var (f, w, pc) = Setup();
        using var fx = f;
        ForkCombatApiTests.Script(w, "race_skin", "void main() { SetLocalInt(OBJECT_SELF, \"skin\", GetLocalInt(OBJECT_SELF, \"skin\") + 1); }");
        string label = "Celestial";
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, label));
        Assert.Equal(1, pc.Locals.Ints["skin"]);
        Assert.Equal(1, ForkTemplates.Remove(w, pc, label));
        Assert.Equal(2, pc.Locals.Ints["skin"]);
    }

    [DataFact]
    public void ABlowFromATemplatedCreatureSpreadsItNowOrLater()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label LA Kind Spread SpreadHit SpreadDC SpreadDelay\n" +
            "0 Biter 0 1 Bitten bite 15+dmg 0\n1 Bitten 0 1 **** **** **** ****\n2 Drainer 0 1 Drained drain 12 2\n3 Drained 0 1 **** **** **** ****\n");
        using var fx = f;
        var (s2, _) = f.Join("Victim");
        var victim = s2.Creature!;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Biter"));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Drainer"));
        foreach (var (row, bite, claw) in new[] { (69, false, true), (70, true, false), (71, false, false), (72, true, true) })
        {
            Assert.Equal(bite, ForkTemplates.SpreadHitMatches("bite", new Item { BaseItem = row }, true));
            Assert.Equal(claw, ForkTemplates.SpreadHitMatches("claw", new Item { BaseItem = row }, true));
        }
        var weapon = new Item { BaseItem = 72 };
        int seen = 0;
        Assert.Empty(ForkTemplates.SpreadFrom(w, pc, victim, weapon, true, 4, dc => { seen = dc; return true; }));   // saved
        Assert.Equal(19, seen);
        Assert.Empty(ForkTemplates.SpreadFrom(w, pc, victim, weapon, false, 4, dc => false));                         // not a creature weapon
        Assert.Equal(new[] { "Bitten" }, ForkTemplates.SpreadFrom(w, pc, victim, weapon, true, 4, dc => false));
        Assert.True(ForkTemplates.Has(victim, "Bitten"));
        weapon.Locals.Strings[ForkTemplates.HitKindLocal] = "drain";
        Assert.False(ForkTemplates.SpreadHitMatches("bite", weapon, true));
        Assert.Equal(new[] { "Drained" }, ForkTemplates.SpreadFrom(w, pc, victim, weapon, true, 4, dc => false));
        Assert.False(ForkTemplates.Has(victim, "Drained"));                                                           // two game hours later
        double due = double.Parse(victim.Locals.Strings[ForkTemplates.PendingLocal].Split('@')[1], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(due - w.GameTime, 2 * w.Clock.HourMs / 1000.0 - 1, 2 * w.Clock.HourMs / 1000.0);               // game hours, not hours of 3600 seconds
        victim.Locals.Strings[ForkTemplates.PendingLocal] = "Drained@0";
        w.System<ForkTemplates>().Step(10f);
        Assert.True(ForkTemplates.Has(victim, "Drained"));
    }

    [Fact]
    public void NaturalDiceMoveAlongTheLadderWithSize()
    {
        Assert.Equal((1, 4), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 6, -1));
        Assert.Equal((1, 8), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 6, 1));
        Assert.Equal((2, 6), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 6, 2));
        Assert.Equal((4, 6), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 4, 5));
        Assert.Equal((1, 2), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 4, -2));
        Assert.Equal((1, 8), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 4, 2));
        Assert.Equal((1, 10), OpenWinter.Game.Combat.NaturalWeapons.Scaled(1, 10, 2));
    }

    [DataFact]
    public void ATemplateMayAddRacialHitDiceToACreatureThatIsNotAPlayers()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label LA Kind RacialClass RacialHD\n0 Wolfish 0 1 12 2\n");
        using var fx = f;
        var npc = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(npc, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        CreatureRules.EnsureInit(w, npc);
        int level = npc.TotalLevel, hp = npc.BaseHitPoints;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, npc, "Wolfish"));
        Assert.Equal(level + 2, npc.TotalLevel);
        Assert.True(npc.BaseHitPoints > hp);
        Assert.Equal(1, ForkTemplates.Remove(w, npc, "Wolfish"));
        Assert.Equal(level, npc.TotalLevel);
        Assert.Equal(hp, npc.BaseHitPoints);
    }

    [DataFact]
    public void APlayerTakesTheHitDiceAsLevelsThatItsExperienceDoesNotLose()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label LA Kind RacialClass RacialHD\n0 Wolfish 0 1 12 2\n");
        using var fx = f;
        CreatureRules.EnsureInit(w, pc);
        var made = pc.Template.GetList("LvlStatList");                                              // a character made in play has its history; the fixture's has none
        if (!pc.Template.Has("LvlStatList")) pc.Template.SetList("LvlStatList", made);
        for (int i = made.Count; i < pc.TotalLevel; i++)
            made.Add(new OpenWinter.Aurora.Formats.GffStruct().SetRowId("LvlStatClass", pc.Classes[0].Class).SetByte("LvlStatHitDie", 0));
        int level = pc.TotalLevel, hp = pc.BaseHitPoints, history = pc.Template.GetList("LvlStatList").Count;
        Assert.Equal(history, level);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Wolfish"));
        Assert.Equal(level + 2, pc.TotalLevel);
        Assert.Equal(2, CreatureRules.TemplateLevels(pc));
        Assert.Equal(level + 2, pc.Template.GetList("LvlStatList").Count);
        Assert.True(pc.BaseHitPoints > hp);
        // experience that is only what the player's own levels need keeps the template's
        CreatureRules.SetXP(w, pc, CreatureRules.XPForLevel(w, level));
        Assert.Equal(level + 2, pc.TotalLevel);
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Wolfish"));
        Assert.Equal(level, pc.TotalLevel);
        Assert.Equal(0, CreatureRules.TemplateLevels(pc));
        Assert.Equal(level, pc.Template.GetList("LvlStatList").Count);
        Assert.Equal(hp, pc.BaseHitPoints);
    }

    [DataFact]
    public void ARegenColumnGivesTaggedFastHealingThatGoesWithTheTemplate()
    {
        var table = "2DA V2.0\n\n  Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow Regen TurnRes Climb\n" +
            "0 Troll **** **** 0 2 **** **** **** 0 0 0 0 0 0 0 0 **** **** **** **** **** **** **** **** 5 4 1\n" +
            "1 Plain **** **** 0 2 **** **** **** 0 0 0 0 0 0 0 0 **** **** **** **** **** **** **** **** **** **** ****\n";
        var (f, w, pc) = Setup(table); using var fx = f;
        var k = EffectConstants.Of(w);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Plain"));
        Assert.DoesNotContain(pc.Effects, e => e.Type == k["EFFECT_TYPE_REGENERATE"]);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Troll"));
        var regen = pc.Effects.Single(e => e.Tag == "OW_TEMPLATE_TROLL" && e.Type == k["EFFECT_TYPE_REGENERATE"]);
        Assert.Equal(5, regen.Ints[0]);
        Assert.True(regen.NextTick > 0);
        Assert.Equal(4, pc.Effects.Single(e => e.Tag == "OW_TEMPLATE_TROLL" && e.Type == k["EFFECT_TYPE_TURN_RESISTANCE_INCREASE"]).Ints[0]);
        Assert.Equal(1, pc.Locals.Ints[CreatureRules.ClimbLocal]);
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Troll"));
        Assert.DoesNotContain(pc.Effects, e => e.Type == k["EFFECT_TYPE_REGENERATE"]);
        Assert.False(pc.Locals.Ints.ContainsKey(CreatureRules.ClimbLocal));
    }

    [DataFact]
    public void AnAlignColumnRefusesTheWrongAxisAndForceAlignFixesItAndGivesItBack()
    {
        var table = "2DA V2.0\n\n  Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow Regen TurnRes Climb Align ForceAlign\n" +
            "0 Angel **** **** 0 2 **** **** **** 0 0 0 0 0 0 0 0 **** **** **** **** **** **** **** **** **** **** **** Good;Neutral Good\n";
        var (f, w, pc) = Setup(table); using var fx = f;
        pc.GoodEvil = 10;
        Assert.Equal(ForkTemplates.WrongAlignment, ForkTemplates.CanTake(w, pc, "Angel"));
        Assert.Equal(ForkTemplates.WrongAlignment, ForkTemplates.Apply(w, pc, "Angel"));
        Assert.False(ForkTemplates.Has(pc, "Angel"));
        pc.GoodEvil = 50;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Angel"));
        Assert.Equal(100, pc.GoodEvil);
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Angel"));
        Assert.Equal(50, pc.GoodEvil);
    }

    /// <summary>F8-81: the handbook's template list says how each is gained (a spread names its source and hit) and whether the PC could.</summary>
    [DataFact]
    public void TheCatalogSaysHowEachTemplateIsGained()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label Name Kind LA Types Spread SpreadHit\n" +
            "0 Biter **** 1 3 **** Bitten bite\n1 Bitten **** 2 2 **** **** ****\n2 Nobody **** 2 1 Dragon **** ****\n");
        using var _f = f;
        string json = System.Text.Json.JsonSerializer.Serialize(ForkTemplates.Catalog(w, pc));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var rows = doc.RootElement.EnumerateArray().ToDictionary(e => e.GetProperty("label").GetString()!);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Biter", rows["Bitten"].GetProperty("from")[0].GetString());
        Assert.Equal("bite", rows["Bitten"].GetProperty("hit").GetString());
        Assert.Equal(ForkTemplates.Done, rows["Bitten"].GetProperty("can").GetInt32());
        Assert.Equal(ForkTemplates.WrongRace, rows["Nobody"].GetProperty("can").GetInt32());   // a human is no dragon
        Assert.Equal(0, rows["Biter"].GetProperty("from").GetArrayLength());

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Empty(ForkTemplates.Catalog(w, pc));
    }

    /// <summary>F8-82: the host switch, off by default; on, the handbook's pick lays a template the character can take, and nothing else.</summary>
    [DataFact]
    public void TheHostSwitchLetsPlayersTakeTemplatesFromTheHandbook()
    {
        var (f, w, pc) = Setup("2DA V2.0\n\n  Label Name Kind LA Types Spread SpreadHit\n" +
            "0 Biter **** 1 3 **** **** ****\n1 Nobody **** 2 1 Dragon **** ****\n");
        using var _f = f;
        string Pick(string label) => System.Text.Json.JsonSerializer.Serialize(new { label });
        Assert.False(ForkTemplates.FreePick(w));
        OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "template-pick", Pick("Biter"));
        Assert.False(ForkTemplates.Has(pc, "Biter"));                     // off: the tabletop rules stand

        Assert.True(ForkTemplates.CanSetFree(w, pc));                     // the single player may switch it
        OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "template-free", "{\"on\":1}");
        Assert.True(ForkTemplates.FreePick(w));
        OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "template-pick", Pick("Nobody"));
        Assert.False(ForkTemplates.Has(pc, "Nobody"));                    // still only what it could take
        OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "template-pick", Pick("Biter"));
        Assert.True(ForkTemplates.Has(pc, "Biter"));
        Assert.Equal(3, ForkTemplates.TemplateLA(w, pc));

        w.Module.Locals.Ints[ForkTemplates.FreeSwitch] = -1;              // the module decides over the host
        Assert.False(ForkTemplates.FreePick(w));
        Assert.False(ForkTemplates.CanSetFree(w, pc));
        w.Module.Locals.Ints.Remove(ForkTemplates.FreeSwitch);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;                     // never under the classic rules
        Assert.False(ForkTemplates.FreePick(w));
    }
}
