using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using OpenWinter.Game.Players;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>G10: divine focuses by class, fork_focus items, Eschew Materials, and the components system choice (request 285).</summary>
public class ForkFocusTests
{
    const int MageArmor = 102, Wizard = 10, Cleric = 2, Druid = 3, Ranger = 7, Paladin = 6;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string spellcomp, string? focus = null)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Caster");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("g10");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_spellcomp", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n" + spellcomp));
        if (focus != null)
            src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkFocus.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
                System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + focus));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    static Item Carry(World w, Creature c, string tag)
    {
        var item = new Item { BaseItem = 24, StackSize = 1, ResRef = tag.ToLowerInvariant(), Tag = tag };
        w.Register(item); c.Inventory.Add(item); item.Possessor = c.Id;
        return item;
    }

    [DataFact]
    public void DivineKindFollowsTheClassAndAlignment()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP M DF\n0 {MageArmor} 0 0 0 1\n"); using var fx = f;
        pc.GoodEvil = 100;
        Assert.Equal(ForkFocus.Holy, ForkFocus.DivineKind(w, pc, Cleric));
        Assert.Equal(ForkFocus.Holy, ForkFocus.DivineKind(w, pc, Paladin));
        Assert.Equal(ForkFocus.Nature, ForkFocus.DivineKind(w, pc, Druid));
        Assert.Equal(ForkFocus.Nature, ForkFocus.DivineKind(w, pc, Ranger));
        pc.GoodEvil = 0;
        Assert.Equal(ForkFocus.Unholy, ForkFocus.DivineKind(w, pc, Cleric));       // an evil cleric uses an unholy symbol
        Assert.Equal(ForkFocus.Nature, ForkFocus.DivineKind(w, pc, Druid));
    }

    [DataFact]
    public void ADivineFocusMustBeOfTheClassKind()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP M DF\n0 {MageArmor} 0 0 0 1\n"); using var fx = f;
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: false).Off2;
        pc.GoodEvil = 100;
        Assert.False(ForkPreCast.HasPouch(w, pc, MageArmor, Druid));
        Carry(w, pc, ForkPreCast.HolySymbolTag);
        Assert.True(ForkPreCast.HasPouch(w, pc, MageArmor, Cleric));
        Assert.False(ForkPreCast.HasPouch(w, pc, MageArmor, Druid));                // a holy symbol is not holly and mistletoe
        Carry(w, pc, ForkFocus.NatureTag);
        Assert.True(ForkPreCast.HasPouch(w, pc, MageArmor, Druid));
        pc.GoodEvil = 0;
        Assert.False(ForkPreCast.HasPouch(w, pc, MageArmor, Cleric));               // an evil cleric needs an unholy symbol
        Carry(w, pc, ForkFocus.UnholyTag);
        Assert.True(ForkPreCast.HasPouch(w, pc, MageArmor, Cleric));
    }

    [DataFact]
    public void EschewMaterialsOnlyFreesUnpricedMaterials()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP M DF\n0 {MageArmor} 0 0 1 0\n"); using var fx = f;
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: false).Off2;
        Assert.False(ForkPreCast.HasPouch(w, pc, MageArmor, Wizard));
        pc.Feats.Add(ForkPreCast.FeatEschewMaterials);
        Assert.True(ForkPreCast.HasPouch(w, pc, MageArmor, Wizard));                // under 1 gp: no pouch needed
        var (f2, w2, pc2) = Setup($"  Spell Gold XP M DF\n0 {MageArmor} 100 0 1 0\n"); using var fx2 = f2;
        w2.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: false).Off2;
        pc2.Feats.Add(ForkPreCast.FeatEschewMaterials);
        Assert.False(ForkPreCast.HasPouch(w2, pc2, MageArmor, Wizard));             // 1 gp or more: cast as usual
    }

    [DataFact]
    public void AFocusTakesItsTagFromTheTableAndCanBeBought()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus\n0 {MageArmor} 0 0 JADE\n",
            "  Label Name Desc Tag Cost Weight Kind\n0 JADE \"玉头饰\" \"价值 1500 金币。\" OW_FOCUS_JADE 1500 1 FOCUS\n"); using var fx = f;
        Assert.Equal("OW_FOCUS_JADE", ForkFocus.TagOf(w, "JADE"));
        Assert.False(ForkPreCast.HasFocus(w, pc, MageArmor));
        pc.Gold = 1000;
        Assert.False(ForkFocus.Buy(w, pc, "JADE"));                                  // too poor: nothing taken
        Assert.Equal(1000, pc.Gold);
        pc.Gold = 2000;
        Assert.True(ForkFocus.Buy(w, pc, "JADE"));
        Assert.Equal(500, pc.Gold);
        Assert.True(ForkPreCast.HasFocus(w, pc, MageArmor));
        Assert.False(ForkFocus.Buy(w, pc, "JADE"));                                  // already carried
        Assert.False(ForkFocus.Buy(w, pc, "NOPE"));
    }

    [DataFact]
    public void AFocusCellWithAlternativesTakesTheOneTheClassMayUse()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus\n0 {MageArmor} 0 0 FONT|MIRROR\n",
            "  Label Name Desc Tag Cost Weight Kind Only\n0 FONT \"圣水盆\" \"x\" OW_F_FONT 100 5 FOCUS DIVINE\n1 MIRROR \"银镜\" \"y\" OW_F_MIRROR 1000 10 FOCUS ARCANE\n"); using var fx = f;
        Assert.False(ForkPreCast.HasFocus(w, pc, MageArmor, Wizard));
        Assert.Equal("MIRROR", ForkFocusShop.Lacking(w, pc, MageArmor, Wizard));
        Assert.Equal("FONT", ForkFocusShop.Lacking(w, pc, MageArmor, Cleric));
        Assert.Equal("银镜", ForkFocus.NameOf(w, "FONT|MIRROR", Wizard));
        Carry(w, pc, "OW_F_FONT");
        Assert.True(ForkPreCast.HasFocus(w, pc, MageArmor, Cleric));
        Assert.False(ForkPreCast.HasFocus(w, pc, MageArmor, Wizard));               // a wizard can't scry with a font
        Assert.True(ForkPreCast.HasFocus(w, pc, MageArmor));                         // class unknown: either will do
    }

    [DataFact]
    public void ASpellLikeAbilityOwesNoGoldFocusOrPouchButKeepsItsExperience()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus M\n0 {MageArmor} 500 0 JADE 1\n",
            "  Label Name Desc Tag Cost Weight Kind\n0 JADE \"玉头饰\" \"x\" OW_FOCUS_JADE 1500 1 FOCUS\n"); using var fx = f;
        w.PnpOff2Choice = World.PnpWith(0, 0, PnpRule.ComponentPouch, leftOut: false).Off2;
        pc.Gold = 0;
        Assert.Equal("components", ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, 0, pc.Id));
        Assert.Null(ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, 0, pc.Id, sla: true));
        ForkPreCast.Pay(w, pc, MageArmor, Wizard, pc.Id, sla: true);
        Assert.Equal(0, pc.Gold);
    }

    [DataFact]
    public void AFormThatCannotSpeakBarsTheSpellBeforeItStartsEvenForAnNpc()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP\n0 {MageArmor} 0 0\n"); using var fx = f;
        pc.Locals.Ints[ForkFormCasting.NoVerbal] = 1;
        Assert.True(SpellTable.Verbal(w, MageArmor));
        Assert.Equal("verbal", ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, 0, pc.Id));
        Assert.Single(ForkPreCast.Missing(w, pc, MageArmor, Wizard, pc.Id));
        Assert.Empty(ForkPreCast.Missing(w, pc, MageArmor, Wizard, pc.Id, NwRules.MetaSilent));      // Silent Spell frees the verbal component
        pc.Locals.Ints[ForkPreCast.PaysLocal] = -1;                                                  // a creature that pays nothing is barred all the same
        Assert.Single(ForkPreCast.Missing(w, pc, MageArmor, Wizard, pc.Id));
    }

    [DataFact]
    public void TheComponentsSystemCanBeLeftToPrc8()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP\n0 {MageArmor} 500 0\n"); using var fx = f;
        pc.Gold = 0;
        Assert.True(ForkSystems.On(w, ForkSystems.Components));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Components)] = ForkSystems.Prc;
        Assert.False(ForkSystems.On(w, ForkSystems.Components));
        Assert.Null(ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, 0, pc.Id));      // PRC8's version: the engine asks nothing
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Components)] = ForkSystems.New;
        Assert.Equal("components", ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, 0, pc.Id));
    }

    [DataFact]
    public void MissingNamesEverythingTheSpellLacksBeforeItStarts()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus\n0 {MageArmor} 500 0 JADE\n",
            "  Label Name Desc Tag Cost Weight Kind\n0 JADE \"玉头饰\" \"价值 1500 金币。\" OW_FOCUS_JADE 1500 1 FOCUS\n"); using var fx = f;
        pc.Gold = 100;
        var lacks = ForkPreCast.Missing(w, pc, MageArmor, Wizard, pc.Id);
        Assert.Equal(2, lacks.Count);
        Assert.Contains("500 gp (you have 100)", lacks[0]);
        Assert.Contains("玉头饰", lacks[1]);
        Assert.Equal("JADE", ForkFocusShop.Lacking(w, pc, MageArmor));
        pc.Gold = 3000;
        Assert.True(ForkFocus.Buy(w, pc, "JADE"));
        Assert.Null(ForkFocusShop.Lacking(w, pc, MageArmor));
        Assert.Empty(ForkPreCast.Missing(w, pc, MageArmor, Wizard, pc.Id));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Components)] = ForkSystems.Prc;
        pc.Gold = 0;
        Assert.Empty(ForkPreCast.Missing(w, pc, MageArmor, Wizard, pc.Id));         // PRC8's version: nothing is asked
    }

    [DataFact]
    public void ASpellDescriptionEndsWithItsComponents()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus M DF\n0 {MageArmor} 500 250 JADE 1 2\n",
            "  Label Name Desc Tag Cost Weight Kind\n0 JADE \"玉头饰\" \"d\" OW_FOCUS_JADE 1500 1 FOCUS\n"); using var fx = f;
        string line = ForkPreCast.ComponentLine(w, MageArmor);
        Assert.StartsWith("成分：", line);
        Assert.Contains("材料／神术法器（价值 500 金币）", line);
        Assert.Contains("器材（玉头饰）", line);
        Assert.Contains("经验（250 点）", line);
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Components)] = ForkSystems.Prc;
        Assert.Equal("", ForkPreCast.ComponentLine(w, MageArmor));
    }

    sealed class Rec : IWorldOutput
    {
        public readonly List<string> Messages = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Messages.Add(text);
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) { }
    }

    [DataFact]
    public void ACastThatLacksItsComponentsIsRefusedAtOnceWithTheReasonsAndTheBuyWindow()
    {
        var (f, w, pc) = Setup($"  Spell Gold XP Focus\n0 {MageArmor} 500 0 JADE\n",
            "  Label Name Desc Tag Cost Weight Kind\n0 JADE \"玉头饰\" \"价值 1500 金币。\" OW_FOCUS_JADE 1500 1 FOCUS\n"); using var fx = f;
        var rec = new Rec();
        w.Output = rec;
        pc.Gold = 100;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = 20 });
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].Memorized[1].Add((MageArmor, 0, true));
        pc.Effects.RemoveAll(e => e.SpellId == MageArmor);
        pc.Actions.Clear();
        pc.Actions.Add(new CastSpellAction { Spell = MageArmor, Target = pc.Id });
        for (int i = 0; i < 20; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.Contains(rec.Messages, m => m.Contains("500 gp (you have 100)"));
        Assert.Contains(rec.Messages, m => m.Contains("玉头饰"));
        Assert.NotNull(w.System<NuiService>().Find(pc, ForkFocusShop.WindowId));         // the buy window is up
        Assert.Equal(1, pc.Classes[0].Memorized.Sum(l => l.Count(m => m.Spell == MageArmor && m.Ready)));   // the slot untouched
        Assert.DoesNotContain(pc.Effects, e => e.SpellId == MageArmor);
        ForkFocusShop.Clicked(w, pc, "click", "buy_JADE");                               // too poor
        Assert.Null(w.Inventory.FindByTag(pc, "OW_FOCUS_JADE"));
        pc.Gold = 3000;
        ForkFocusShop.Offer(w, pc, MageArmor);
        ForkFocusShop.Clicked(w, pc, "click", "buy_JADE");
        Assert.NotNull(w.Inventory.FindByTag(pc, "OW_FOCUS_JADE"));
        Assert.Equal(1500, pc.Gold);
        Assert.Null(w.System<NuiService>().Find(pc, ForkFocusShop.WindowId));            // it closes after buying
    }
}
