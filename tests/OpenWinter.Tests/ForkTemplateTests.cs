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
        "3 Acquired Holy_one **** 1 2 **** **** **** 0 0 0 0 0 0 0 0 **** **** **** **** **** **** **** ****\n";

    // PRC8's templates.2da, its rows 0 and 1, the second with level adjustment 2
    const string PrcTable = "  LABEL LA\n0 Other 1\n1 Fiendish 2\n";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Templated");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("templates332");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + Table));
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
}
