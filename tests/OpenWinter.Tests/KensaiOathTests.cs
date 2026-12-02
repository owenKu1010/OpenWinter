using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 160: the Kensai's broken oath and atonement (KensaiRules, Complete Warrior p.50–51).</summary>
public class KensaiOathTests
{
    const int Fighter = 4, Atonement = 1;

    static (World W, OpenWinter.Game.Areas.Area Area, Creature K) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("kensai oath");
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\n\n Feat Class\n0 {KensaiRules.FeatSignature} {Fighter}\n"));
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n Label HostileSetting\n0 Bless 0\n1 PRC_Atonement 0\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var k = Person(w, area, "Kensai", 100, 50);
        k.Feats.Add(KensaiRules.FeatSignature);
        k.Classes.Add(new CreatureClass { Class = Fighter, Level = 4 });
        return (w, area, k);
    }

    static Creature Person(World w, OpenWinter.Game.Areas.Area area, string name, int law, int good)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString(name), LawfulChaotic = law, GoodEvil = good };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    static Item Signature(World w, Creature k)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1).SetInt("StackSize", 1));
        w.Register(item);
        Assert.NotNull(w.Inventory.MoveTo(item, k));
        item.Locals.Strings["ZH_KS_OWNER"] = w.System<PersistenceSystem>().GetUuid(k);
        return item;
    }

    [DataFact]
    public void TurningFromLawStaysBrokenUntilAnAtonement()
    {
        var (w, area, k) = Make();
        Assert.Equal(Fighter, KensaiRules.ClassId(w));
        KensaiRules.Poll(w);
        Assert.False(KensaiRules.Broken(k));
        Assert.True(KensaiRules.Has(w, k, KensaiRules.FeatSignature));

        k.LawfulChaotic = 50;                                                   // neutral now
        KensaiRules.Poll(w);
        Assert.True(KensaiRules.Broken(k));
        k.LawfulChaotic = 100;                                                  // lawful again is not enough
        KensaiRules.Poll(w);
        Assert.False(KensaiRules.Keeps(w, k));
        Assert.False(KensaiRules.Has(w, k, KensaiRules.FeatSignature));
        Assert.True(KensaiRules.BarsLevel(w, k, Fighter));
        Assert.Contains(ProgressionRules.ClassErrors(w, k, Fighter, player: false), e => e.Message.Contains("atonement"));
        Assert.False(KensaiRules.BarsLevel(w, k, 0));

        var chaotic = Person(w, area, "Chaotic priest", 0, 50);
        KensaiRules.SpellLanded(w, k, chaotic.Id, Atonement);                  // not of its alignment
        Assert.True(KensaiRules.Broken(k));
        var lawful = Person(w, area, "Lawful priest", 100, 50);
        KensaiRules.SpellLanded(w, k, lawful.Id, 0);                           // not an atonement
        Assert.True(KensaiRules.Broken(k));
        KensaiRules.SpellLanded(w, k, lawful.Id, Atonement);
        Assert.False(KensaiRules.Broken(k));
        Assert.True(KensaiRules.Has(w, k, KensaiRules.FeatSignature));
        Assert.DoesNotContain(ProgressionRules.ClassErrors(w, k, Fighter, player: false), e => e.Message.Contains("atonement"));
    }

    [DataFact]
    public void AnAtonementBeforeTurningLawfulHoldsUntilLawful()
    {
        var (w, _, k) = Make();
        Assert.True(KensaiRules.BreakOath(w, k, KensaiRules.Script));
        Assert.False(KensaiRules.BreakOath(w, k, KensaiRules.Script));         // once
        k.LawfulChaotic = 50;
        Assert.True(KensaiRules.Atone(w, k));
        KensaiRules.Poll(w);
        Assert.False(KensaiRules.Broken(k));                                   // not broken anew while it turns back
        Assert.False(KensaiRules.Keeps(w, k));                                 // but not lawful yet
        k.LawfulChaotic = 100;
        KensaiRules.Poll(w);
        Assert.True(KensaiRules.Keeps(w, k));
        Assert.False(k.Locals.Ints.ContainsKey(KensaiRules.AtonedLocal));
        k.LawfulChaotic = 50;
        KensaiRules.Poll(w);
        Assert.True(KensaiRules.Broken(k));                                    // a new fall
        Assert.False(KensaiRules.Atone(w, Person(w, k.Area!, "Nobody", 100, 50)));
    }

    [DataFact]
    public void GivingOrSellingTheSignatureWeaponBreaksTheOath()
    {
        var (w, area, k) = Make();
        var weapon = Signature(w, k);
        Assert.True(w.Inventory.Drop(weapon, new Location(area.Id, new(46, 15, 0), 0), k));   // dropped: only the event
        Assert.False(KensaiRules.Broken(k));
        Assert.NotNull(w.Inventory.MoveTo(weapon, k, k));

        var other = Person(w, area, "Friend", 100, 50);
        var plain = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1).SetInt("StackSize", 1));
        w.Register(plain);
        w.Inventory.MoveTo(plain, k);
        w.Inventory.MoveTo(plain, other, actor: k);                            // another sword
        Assert.False(KensaiRules.Broken(k));
        Assert.NotNull(w.Inventory.MoveTo(weapon, other, actor: k));
        Assert.True(KensaiRules.Broken(k));

        var (w2, area2, k2) = Make();
        var sold = Signature(w2, k2);
        var store = new Store();
        w2.AddToArea(store, area2, k2.Position, 0);
        Assert.NotNull(w2.Inventory.MoveTo(sold, store, actor: k2));
        Assert.True(KensaiRules.Broken(k2));

        var (w3, area3, k3) = Make();
        var taken = Signature(w3, k3);
        var thief = Person(w3, area3, "Thief", 50, 50);
        Assert.NotNull(w3.Inventory.MoveTo(taken, thief, actor: thief));       // stolen, not given
        Assert.False(KensaiRules.Broken(k3));
    }

    [DataFact]
    public void TheClassicRulesLookAtAlignmentOnly()
    {
        var (w, area, k) = Make(classic: true);
        k.LawfulChaotic = 50;
        KensaiRules.Poll(w);
        Assert.False(KensaiRules.Broken(k));
        Assert.False(KensaiRules.Keeps(w, k));
        k.LawfulChaotic = 100;
        Assert.True(KensaiRules.Keeps(w, k));
        Assert.False(KensaiRules.BreakOath(w, k, KensaiRules.Script));
        var weapon = Signature(w, k);
        w.Inventory.MoveTo(weapon, Person(w, area, "Friend", 100, 50), actor: k);
        Assert.False(KensaiRules.Broken(k));
        Assert.True(KensaiRules.Keeps(w, k));
    }
}
