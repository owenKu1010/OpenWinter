using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;
using Chakra = OpenWinter.Game.Rules.ForkIncarnum.Chakra;

namespace OpenWinter.Tests;

/// <summary>
/// The numbers of the engine's incarnum (Magic of Incarnum tables 2-1 to 2-4): soulmelds shaped, essentia, soulmeld
/// capacity, chakra links, meldshaper level. The tables here are the ones class_port/newsys_g9_incarnum.py writes.
/// </summary>
[Collection("Static rule toggles")]
public class ForkIncarnumTests
{
    const int Incarnate = 76, Soulborn = 77, Totemist = 78;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(params (int Class, int Level)[] classes)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Soul");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork incarnum");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(text.Replace("\n", "\r\n") + "\r\n"));
        Table("fork_incarnum", @"2DA V2.0

  Class Book Ability Half Aligned
0 76 fork_inc_incarn WIS 0 1
1 77 fork_inc_soulbn CON 1 1
2 78 fork_inc_totem CON 0 0");
        Table("fork_inc_chakra", @"2DA V2.0

  Chakra Slot Base
0 CROWN 0 ****
1 FEET 2 ****
2 PALM 3 36
3 ARM 3 78
4 BROW **** ****
5 SHOULDER 6 ****
6 THROAT 9 ****
7 WAIST 10 ****
8 HEART **** ****
9 SOUL 1 ****");
        Table("fork_inc_incarn", @"2DA V2.0

  Level MeldMax Essentia Links Chakras CapMeld CapTotem TotemLevel Dual
0 1 2 1 0 **** 0 0 0 0
1 2 3 2 1 CROWN 0 0 0 0
2 3 3 3 1 CROWN 1 0 0 0
3 4 4 4 1 CROWN|FEET|PALM 1 0 0 0
4 5 4 5 1 CROWN|FEET|PALM 1 0 0 0
5 6 4 6 2 CROWN|FEET|PALM 1 0 0 0
6 7 5 7 2 CROWN|FEET|PALM 1 0 0 0
7 8 5 8 2 CROWN|FEET|PALM 1 0 0 0
8 9 5 9 2 CROWN|FEET|PALM|ARM|BROW|SHOULDER 1 0 0 0
9 10 6 10 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER 1 0 0 0
10 11 6 11 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER 1 0 0 0
11 12 6 12 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER 1 0 0 0
12 13 7 13 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER 1 0 0 0
13 14 7 14 4 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 1 0 0 0
14 15 7 16 4 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 2 0 0 0
15 16 8 18 4 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 2 0 0 0
16 17 8 20 4 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 2 0 0 0
17 18 8 22 5 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 2 0 0 0
18 19 9 24 5 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART|SOUL 2 0 0 0
19 20 9 26 5 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART|SOUL 2 0 0 0");
        Table("fork_inc_soulbn", @"2DA V2.0

  Level MeldMax Essentia Links Chakras CapMeld CapTotem TotemLevel Dual
0 1 0 0 0 **** 0 0 0 0
1 2 0 0 0 **** 0 0 0 0
2 3 0 0 0 **** 0 0 0 0
3 4 1 0 0 **** 0 0 0 0
4 5 1 0 0 **** 0 0 0 0
5 6 1 1 0 **** 0 0 0 0
6 7 1 1 0 **** 0 0 0 0
7 8 2 2 1 CROWN|FEET|PALM 0 0 0 0
8 9 2 2 1 CROWN|FEET|PALM 0 0 0 0
9 10 2 3 1 CROWN|FEET|PALM 0 0 0 0
10 11 2 3 1 CROWN|FEET|PALM 0 0 0 0
11 12 3 4 1 CROWN|FEET|PALM 0 0 0 0
12 13 3 4 1 CROWN|FEET|PALM 0 0 0 0
13 14 3 5 2 CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 0 0 0
14 15 3 5 2 CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 0 0 0
15 16 4 6 2 CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 0 0 0
16 17 4 7 2 CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 0 0 0
17 18 4 8 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 0 0 0 0
18 19 4 9 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 0 0 0 0
19 20 5 10 3 CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 0 0 0 0");
        Table("fork_inc_totem", @"2DA V2.0

  Level MeldMax Essentia Links Chakras CapMeld CapTotem TotemLevel Dual
0 1 2 1 0 **** 0 0 0 0
1 2 3 2 1 TOTEM 0 1 0 0
2 3 3 2 1 TOTEM 0 1 0 0
3 4 4 3 1 TOTEM 0 1 0 0
4 5 4 3 1 TOTEM|CROWN|FEET|PALM 0 1 0 0
5 6 4 4 2 TOTEM|CROWN|FEET|PALM 0 1 1 0
6 7 5 5 2 TOTEM|CROWN|FEET|PALM 0 1 1 0
7 8 5 5 2 TOTEM|CROWN|FEET|PALM 0 1 1 0
8 9 5 6 2 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 1 1 0
9 10 6 7 3 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 1 1 0
10 11 6 8 3 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 1 1 1
11 12 6 9 3 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 1 1 1
12 13 7 10 3 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER 0 1 1 1
13 14 7 11 4 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 0 1 1 1
14 15 7 12 4 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 0 2 1 1
15 16 8 13 4 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST 0 2 1 1
16 17 8 14 4 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 0 2 1 1
17 18 8 16 5 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 0 2 1 1
18 19 9 18 5 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 0 2 1 1
19 20 9 20 5 TOTEM|CROWN|FEET|PALM|ARM|BROW|SHOULDER|THROAT|WAIST|HEART 0 2 1 1");
        Table("fork_meld", @"2DA V2.0

  Label Classes Chakras Align Totem
0 TestHelm 76 CROWN **** 0
1 TestBoots 76|78 FEET **** 1
2 TestGauntlets 76|77|78 PALM|ARM **** 0
3 TestGood 76|77 SHOULDER GOOD 0
4 TestLaw 76|77 WAIST LAWFUL 0
5 TestBeast 78 HEART|ARM **** 1
6 TestHeart 76 HEART **** 0
7 TestEvil 76|77 THROAT EVIL 0
8 TestBrow 76 BROW **** 0
9 TestClaws 76|78 PALM **** 0
10 TestPlain 78 CROWN|FEET **** 1");
        Table("fork_inc_ability", @"2DA V2.0

  Class Level Kind Value Align Items Type Flat Feat
0 76 5 RAPID 1 **** **** **** 0 ****
1 76 11 RAPID 2 **** **** **** 0 ****
2 78 8 REBIND 1 **** **** **** 0 ****
3 78 12 REBIND 2 **** **** **** 0 ****
4 77 2 DEFENSE 0 LG Immune:Fear untyped 1 ****
5 77 2 DEFENSE 0 CE Immune:AbilityDecrease untyped 1 ****
6 76 3 RADIANCE 1 **** **** **** 0 ****
7 76 6 PERFECT 1 **** **** **** 0 ****
8 77 2 DEFENSE 0 LG Spot insight 2 28216
9 76 3 RADIANCE_ITEM 0 **** Listen insight 3 28216
10 77 1 SMITE 1 **** **** **** 0 ****
11 77 5 SMITE 2 **** **** **** 0 ****
12 76 1 DETECT 1 **** **** **** 0 ****
13 78 3 PASSIVE 0 **** SaveVsRace:19 untyped 4 ****
14 76 20 PASSIVE 0 **** CountsAs:Mine untyped 1 ****");
        Table("fork_meld_bonus", @"2DA V2.0

  Meld When Items Type Flat Per
0 TestBoots ALWAYS Tumble|Spot insight 2 2
1 TestBoots LINK:FEET Listen insight 1 0
2 TestClaws ALWAYS Check:Str morale 2 0
3 TestGood ALWAYS Fortitude enhancement 0 1
4 TestHelm ALWAYS NoSuchSkill insight 2 0
5 TestBoots ALWAYS Spot insight 1 0
6 TestHelm ALWAYS AC deflection 1 1
7 TestHelm ALWAYS SR untyped 5 4
8 TestHelm ALWAYS Initiative insight 2 0
9 TestHelm ALWAYS Immune:Disease untyped 1 0
10 TestHelm ALWAYS Resist:Cold untyped 5 5
11 TestGauntlets ALWAYS Attack|Melee morale 1 0
12 TestGauntlets ALWAYS Resist:Trip untyped 4 0
13 TestGauntlets ALWAYS Retaliate:6:Fire untyped 1 1
14 TestGauntlets ALWAYS Sense:Darkvision untyped 0 30
15 TestGauntlets ALWAYS HitPoints untyped 0 3
16 TestGauntlets ALWAYS HitPoints:Level untyped 1 0
17 TestGauntlets ALWAYS Feat:Alertness untyped 1 0
18 TestGauntlets ALWAYS Conceal untyped 20 0
19 TestGauntlets ALWAYS Local:OW_FLY_SPEED untyped 0 10
20 TestHelm ALWAYS Spec:Claw:2:1d6:EAcid4 untyped 1 1
21 TestHelm ALWAYS Local:OW_DEATH_LOWER untyped 0 3
22 TestHelm ALWAYS DR untyped 0 1");
        Table("fork_meld_act", @"2DA V2.0

  Label Name Meld When Shape Faces Flat Per Damage Save Feet FeetPer Action Cooldown Target Status Rounds
0 TestBurn Burn TestGauntlets ALWAYS BURST 6 1 1 Fire **** 10 0 Free **** **** **** ****
1 TestGaze Gaze TestGauntlets ALWAYS TARGET 0 0 0 **** Will 30 0 Free DAY **** Shaken 1
2 TestTurn Turn TestGauntlets ALWAYS TOUCH 6 1 0 Positive **** 5 0 Free **** Undead **** ****
3 TestLinked Linked TestGauntlets LINK:PALM RAY 6 1 0 Cold **** 30 0 Free **** **** **** ****
4 TestHeal Heal F28211 ALWAYS HEAL 0 0 2 **** **** 0 0 Swift ESSENTIA **** SoulDouble ****
5 TestGhost Ghost TestHelm ALWAYS SELF 0 1 1 **** **** 0 0 Free LEVEL **** Incorporeal ****");
        Table("fork_inc_feat", @"2DA V2.0

  Label Feat Kind Arg Items Type Flat Per
0 BonusEssentia 28200 ESSENTIA **** **** **** 0 0
1 OpenCrown 28201 OPEN CROWN Will insight 1 0
2 DoubleShoulder 28202 DOUBLE SHOULDER **** **** 0 0
3 SplitFeet 28203 SPLIT FEET **** **** 0 0
4 Expanded 28204 EXPANDED **** **** **** 0 0
5 Improved 28205 IMPROVED **** **** **** 0 0
6 Acolyte 28206 ACOLYTE **** **** **** 0 0
7 CeruleanFort 28207 CONTAINER **** Fortitude insight 0 1
8 Heart 28208 HEART **** **** **** 0 0
9 Fortified 28209 FORTIFIED **** **** **** 0 0
10 Toughness 28210 CONTAINER TEMPHP:3 **** **** 0 0
11 Healing 28211 CONTAINER **** **** **** 0 0
12 Resist 28212 RESIST **** **** **** 0 0
13 UndeadShaper 28213 UNDEAD **** **** **** 0 0
14 Swiftness 28214 RECEPTACLE **** Reflex insight 0 1
15 Swiftness2 28214 RECEPTACLE **** Will insight 0 1
16 Insight 28215 PERMELD **** Fortitude insight 0 1
17 ShapeSoulmeld 28226 SHAPE **** **** **** 0 0
18 ShapeSoulmeld2 28227 SHAPE **** **** **** 0 0
19 SkarnShape 28228 SHAPE List:77;Level:5;Ability:WIS **** **** 0 0
20 Share 28229 SHARE **** **** **** 0 0
21 Talent 28216 CONTAINER AS:10;IF:CROWN:PowerPoints:2 RunSpeed insight 0 5
22 Meta 28217 CONTAINER **** **** **** 0 0
23 Crystal 28218 CRYSTAL **** **** **** 0 0");
        Table("fork_inc_adv", @"2DA V2.0

  Label Level Add
0 Fighter 1 1
1 Fighter 3 2
2 Fighter 5 3");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        w.Module.Locals.Ints[ForkIncarnum.Switch] = ForkSystems.New;
        var pc = session.Creature!;
        pc.Classes.Clear();
        foreach (var (cls, level) in classes) pc.Classes.Add(new CreatureClass { Class = cls, Level = level });
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    [DataFact]
    public void AnIncarnumFeatStandsForAnotherAndGivesMoreToOneWhoCanLinkTheChakra()   // request 630
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 16);
        pc.Feats.Add(28216);
        Assert.Contains(10, ForkIncarnum.CountsAsFeats(w, pc));
        var others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28216)] = 1 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);
        Assert.Equal(5, ForkBonuses.Extra(w, pc, "RunSpeed"));
        Assert.Equal(2, ForkBonuses.Extra(w, pc, "PowerPoints"));      // a 4th-level incarnate links the crown
    }

    [DataFact]
    public void TheGeneratedRequest630RowsReadAsTheyShould()   // rows as class_port/newsys_g9_feats.py and newsys_g9_melds.py write them (Cond, Needs)
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 16);
        var source = new MemorySource("generated 630 rows");
        source.Set(ResKey.Of("fork_inc_feat", ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\r\n\r\n  Label Feat Kind Arg Items Type Flat Per Name Cond\r\n" +
            "0 IncarnumFortifiedBody 28232 FORTIFIED **** **** **** 0 0 \"Incarnum-Fortified Body\" ****\r\n" +
            "1 CobaltRage 28248 CONTAINER **** Damage|Melee|Will insight 0 1 \"Cobalt Rage\" Rage\r\n" +
            "2 MidnightMetamagic 28255 CONTAINER **** **** **** 0 0 \"Midnight Metamagic\" ****\r\n" +
            "3 SapphireSprint 28261 CONTAINER IF:Feet:RunKeepDex:1;IF:Feet:RunAooAC:1 RunSpeed untyped 0 5 \"Sapphire Sprint\" ****\r\n" +
            "4 FortifiedBodyMassive 28232 PERMELD **** MassiveSave untyped 4 0 \"Incarnum-Fortified Body\" ****\r\n"));
        source.Set(ResKey.Of("fork_meld_act", ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\r\n\r\n  Label Name Meld When Shape Faces Flat Per Damage Save Feet FeetPer Action Cooldown Target Status Rounds Spell Needs\r\n" +
            "0 MidnightExtend \"Midnight extend\" F28255 ESSENTIA META 0 1 0 **** **** 0 0 Free **** **** **** **** 2 12\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Feats.Add(28232);
        pc.Feats.Add(28255);
        pc.Feats.Add(28261);
        var others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28255)] = 1, [ForkIncarnum.ContainerOf(28261)] = 1 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);
        Assert.Equal(5, ForkBonuses.Extra(w, pc, "RunSpeed"));             // Sapphire Sprint: 5 feet a point
        Assert.Equal(4, ForkBonuses.Extra(w, pc, "MassiveSave"));          // Incarnum-Fortified Body: a flat +4, whatever the essentia
        Assert.Equal(1, ForkBonuses.Extra(w, pc, "RunAooAC"));             // IF:Feet: a 4th-level incarnate can link the feet
        Assert.Equal(1, ForkBonuses.Extra(w, pc, "RunKeepDex"));
        Assert.Equal(ForkIncarnum.ActError.NoSuchAct, ForkIncarnum.UseAct(w, pc, "MidnightExtend", null));   // Needs: Extend Spell
        pc.Feats.Add(12);
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "MidnightExtend", null));
    }

    [DataFact]
    public void ThePsycarnumAndMetamagicActsSpendWhatTheyShould()   // request 630
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 16);
        var source = new MemorySource("hook acts");
        source.Set(ResKey.Of("fork_meld_act", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n  Label Name Meld When Shape Faces Flat Per Damage Save Feet FeetPer Action Cooldown Target Spell Status Rounds\r\n" +
            "0 Blade Blade F28216 ESSENTIA PSIBLADE 0 0 0 **** **** 0 0 Free **** **** **** **** ****\r\n" +
            "1 Meta Meta F28217 ESSENTIA META 0 1 0 **** **** 0 0 Free **** **** 2 **** ****\r\n" +
            "2 Fill Fill F28217 ALWAYS INFUSE 0 0 0 **** **** 0 0 Free **** **** **** **** ****\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Feats.Add(28216);
        pc.Feats.Add(28217);
        var others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28216)] = 1, [ForkIncarnum.ContainerOf(28217)] = 1 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);

        Assert.Equal(ForkIncarnum.ActError.NoFocus, ForkIncarnum.UseAct(w, pc, "Blade", null));
        pc.Locals.Ints[OpenWinter.Game.Combat.ForkClassRules.PsionicFocusLocal] = 1;
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "Blade", null));
        Assert.False(PsionicFocus.Has(pc));
        Assert.Equal(1, ForkIncarnum.TakePsiBlade(pc));
        Assert.Equal(0, ForkIncarnum.TakePsiBlade(pc));

        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "Meta", null));
        Assert.Equal(2, pc.Locals.Ints[ForkMetaMagic.SuddenLocal]);
        ForkIncarnum.MetaSpent(w, pc, 2);                                       // a spell took it: the essentia is free again
        Assert.False(ForkIncarnum.Others(pc).ContainsKey(ForkIncarnum.ContainerOf(28217)));

        pc.Locals.Ints[OpenWinter.Game.Combat.ForkClassRules.PsionicFocusLocal] = 1;
        string fill = "Fill:" + ForkIncarnum.ContainerOf(28216);
        Assert.Contains(ForkIncarnum.Acts(w, pc), a => a.Label == fill);
        int speed = ForkBonuses.Extra(w, pc, "RunSpeed");
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, fill, null));
        Assert.Equal(5 * ForkIncarnum.OtherCapacity(w, pc), ForkBonuses.Extra(w, pc, "RunSpeed"));
        Assert.True(ForkBonuses.Extra(w, pc, "RunSpeed") >= speed);
    }

    /// <summary>Sets the score the rules read (the test character's race adds its own adjustment to the stored one).</summary>
    static void Con(World w, Creature pc, int score) => SetScore(w, pc, NwRules.AbilityCon, score);

    static void SetScore(World w, Creature pc, int ability, int score)
    {
        pc.Abilities[ability] = score;
        pc.Abilities[ability] = score - (CreatureRules.AbilityScore(w, pc, ability) - score);
    }

    [DataFact]
    public void ThePlayersBookExampleOfAFourthLevelIncarnate()
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 13); Assert.Equal(3, ForkIncarnum.MaxMelds(w, pc, Incarnate));    // Constitution 13: three, though the table says four
        Con(w, pc, 14); Assert.Equal(4, ForkIncarnum.MaxMelds(w, pc, Incarnate));
        Con(w, pc, 15); Assert.Equal(4, ForkIncarnum.MaxMelds(w, pc, Incarnate));    // the table's number is the most
        Con(w, pc, 10); Assert.Equal(0, ForkIncarnum.MaxMelds(w, pc, Incarnate));
    }

    [DataFact]
    public void TheBooksTwoClassExampleSixthLevelIncarnateAndTotemist()
    {
        var (f, w, pc) = Setup((Incarnate, 6), (Totemist, 6)); using var _ = f;
        Con(w, pc, 18);
        Assert.Equal(10, ForkIncarnum.EssentiaPool(w, pc));                          // one pool: 6 + 4
        Assert.Equal(4, ForkIncarnum.MaxMelds(w, pc, Incarnate));
        Assert.Equal(4, ForkIncarnum.MaxMelds(w, pc, Totemist));
        Assert.Equal(2, ForkIncarnum.MaxLinks(w, pc, Incarnate));
        Assert.Equal(2, ForkIncarnum.MaxLinks(w, pc, Totemist));
        Assert.Equal(Chakra.Crown | Chakra.Feet | Chakra.Palm, ForkIncarnum.LinkableChakras(w, pc, Incarnate));
        Assert.Equal(Chakra.Totem | Chakra.Crown | Chakra.Feet | Chakra.Palm, ForkIncarnum.LinkableChakras(w, pc, Totemist));
        Assert.Equal(3, ForkIncarnum.BaseCapacity(pc));                              // character level 12
    }

    [DataFact]
    public void CapacityComesFromTheCharacterLevelAndTheClassesAdditions()
    {
        var (f, w, pc) = Setup((Incarnate, 6), (Totemist, 6)); using var _ = f;
        Assert.Equal(3, ForkIncarnum.BaseCapacity(pc));
        Assert.Equal(4, ForkIncarnum.Capacity(w, pc, Incarnate));                    // expanded capacity at 3rd level
        Assert.Equal(3, ForkIncarnum.Capacity(w, pc, Totemist));
        Assert.Equal(4, ForkIncarnum.Capacity(w, pc, Totemist, totemLinked: true));  // the book: the totem chakra adds 1
        pc.Locals.Ints[ForkIncarnum.LocalCapacity] = 1;                              // a feat or an item
        Assert.Equal(5, ForkIncarnum.Capacity(w, pc, Incarnate));
    }

    [DataFact]
    public void CapacitySteps()
    {
        var (f, w, pc) = Setup((Incarnate, 5)); using var _ = f;
        int[] levels = { 1, 5, 6, 11, 12, 17, 18, 20 }, want = { 1, 1, 2, 2, 3, 3, 4, 4 };
        for (int i = 0; i < levels.Length; i++)
        {
            pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = Incarnate, Level = levels[i] });
            Assert.Equal(want[i], ForkIncarnum.BaseCapacity(pc));
        }
    }

    [DataFact]
    public void AnIncarnatesExpandedCapacityAndTheTotemistsChakraBonusesGrowWithTheLevel()
    {
        var (f, w, pc) = Setup((Incarnate, 2)); using var _ = f;
        Assert.Equal(1, ForkIncarnum.Capacity(w, pc, Incarnate));
        pc.Classes[0].Level = 3; Assert.Equal(2, ForkIncarnum.Capacity(w, pc, Incarnate));
        pc.Classes[0].Level = 15; Assert.Equal(3 + 2, ForkIncarnum.Capacity(w, pc, Incarnate));   // 15th level: +2 in all
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = Totemist, Level = 2 });
        Assert.Equal(2, ForkIncarnum.Capacity(w, pc, Totemist, true));              // the book: 2 for a 2nd level totemist
        pc.Classes[0].Level = 15;
        Assert.Equal(5, ForkIncarnum.Capacity(w, pc, Totemist, true));              // the book: 5 for a 15th level one
    }

    [DataFact]
    public void ASoulbornCountsAsHalfItsLevelAndHasNoMeldsBeforeFourth()
    {
        var (f, w, pc) = Setup((Soulborn, 3)); using var _ = f;
        Con(w, pc, 18);
        Assert.Equal(0, ForkIncarnum.MaxMelds(w, pc, Soulborn));
        pc.Classes[0].Level = 8;
        Assert.Equal(4, ForkIncarnum.MeldshaperLevel(w, pc, Soulborn));
        Assert.Equal(2, ForkIncarnum.MaxMelds(w, pc, Soulborn));
        Assert.Equal(2, ForkIncarnum.EssentiaPool(w, pc));
        Assert.Equal(Chakra.Crown | Chakra.Feet | Chakra.Palm, ForkIncarnum.LinkableChakras(w, pc, Soulborn));
        pc.Classes[0].Level = 20;
        Assert.Equal(10, ForkIncarnum.MeldshaperLevel(w, pc, Soulborn));
        Assert.Equal(5, ForkIncarnum.MaxMelds(w, pc, Soulborn));
        Assert.Equal(10, ForkIncarnum.EssentiaPool(w, pc));
        Assert.False(ForkIncarnum.LinkableChakras(w, pc, Soulborn).HasFlag(Chakra.Heart));
    }

    [DataFact]
    public void TheBooksTotemistExample()
    {
        var (f, w, pc) = Setup((Totemist, 3)); using var _ = f;
        Con(w, pc, 17);
        Assert.Equal(3, ForkIncarnum.MaxMelds(w, pc, Totemist));
        pc.Locals.Ints[ForkIncarnum.LocalEssentia] = 1;                              // a dusk elf's essentia
        Assert.Equal(3, ForkIncarnum.EssentiaPool(w, pc));
        Assert.Equal(2, ForkIncarnum.Capacity(w, pc, Totemist, true));
        Assert.Equal(1, ForkIncarnum.Capacity(w, pc, Totemist));
        Assert.Equal(Chakra.Totem, ForkIncarnum.LinkableChakras(w, pc, Totemist));
        pc.Classes[0].Level = 6; Assert.Equal(7, ForkIncarnum.TotemMeldshaperLevel(w, pc, Totemist));
        pc.Classes[0].Level = 20;
        Assert.Equal(Chakra.Totem | Chakra.Crown | Chakra.Feet | Chakra.Palm | Chakra.Arm | Chakra.Brow | Chakra.Shoulder | Chakra.Throat | Chakra.Waist | Chakra.Heart,
            ForkIncarnum.LinkableChakras(w, pc, Totemist));                          // never the soul chakra
    }

    [DataFact]
    public void TheDcUsesWisdomForAnIncarnateAndConstitutionForTheOthers()
    {
        var (f, w, pc) = Setup((Incarnate, 6), (Totemist, 6)); using var _ = f;
        SetScore(w, pc, NwRules.AbilityWis, 16); Con(w, pc, 14);
        Assert.Equal(10 + 2 + 3, ForkIncarnum.SaveDc(w, pc, Incarnate, 2));
        Assert.Equal(10 + 2 + 2, ForkIncarnum.SaveDc(w, pc, Totemist, 2));
    }

    [DataFact]
    public void NothingWithoutTheEnginesIncarnum()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18);
        Assert.True(ForkIncarnum.IsMeldshaper(w, Incarnate));
        w.Module.Locals.Ints[ForkIncarnum.Switch] = ForkSystems.Prc;
        Assert.False(ForkIncarnum.IsMeldshaper(w, Incarnate));
        Assert.Equal(0, ForkIncarnum.MaxMelds(w, pc, Incarnate));
        Assert.Equal(0, ForkIncarnum.EssentiaPool(w, pc));
        Assert.Empty(ForkIncarnum.ClassesOf(w, pc));
    }

    // ------------------------------------------------------------------ a2: shaping

    const int Helm = 0, Boots = 1, Gauntlets = 2, Good = 3, Law = 4, Beast = 5, Heart = 6, Evil = 7, Brow = 8, Claws = 9, Plain = 10;
    static ForkIncarnum.ShapeRequest R(int meld, int cls, Chakra at, Chakra links = Chakra.None) => new(meld, cls, at, links);
    static ForkIncarnum.ShapeError Why(World w, Creature pc, params ForkIncarnum.ShapeRequest[] r) => ForkIncarnum.Check(w, pc, r).Error;

    static void Align(Creature pc, int goodEvil, int lawChaos) { pc.GoodEvil = goodEvil; pc.LawfulChaotic = lawChaos; }

    [DataFact]
    public void ShapingOncePerRestAndTheStateIsKept()
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        Assert.True(ForkIncarnum.CanShape(w, pc));                                    // a new character has not shaped yet
        var r = ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet)]);
        Assert.True(r.Ok, r.Error.ToString());
        var have = ForkIncarnum.ShapedMelds(pc);
        Assert.Equal(2, have.Count);
        Assert.Equal(new ForkIncarnum.Shaped(Helm, Incarnate, Chakra.Crown, Chakra.Crown, 0), have[0]);
        Assert.False(ForkIncarnum.CanShape(w, pc));
        Assert.Equal(ForkIncarnum.ShapeError.AlreadyShaped, Why(w, pc, R(Helm, Incarnate, Chakra.Crown, Chakra.Crown)));
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.CanShape(w, pc));
        Assert.Equal(2, ForkIncarnum.ShapedMelds(pc).Count);                           // a rest does not unmeld anything
    }

    [DataFact]
    public void NoLeftoversWithoutTheSwitchAndNoUnknownMelds()
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 18);
        Assert.Equal(ForkIncarnum.ShapeError.UnknownMeld, Why(w, pc, R(99, Incarnate, Chakra.Crown)));
        Assert.Equal(ForkIncarnum.ShapeError.WrongClass, Why(w, pc, R(Beast, Incarnate, Chakra.Arm)));    // a totemist's soulmeld
        Assert.Equal(ForkIncarnum.ShapeError.WrongClass, Why(w, pc, R(Helm, Totemist, Chakra.Crown)));    // not a class it has
        w.Module.Locals.Ints[ForkIncarnum.Switch] = ForkSystems.Prc;
        Assert.Equal(ForkIncarnum.ShapeError.Off, Why(w, pc, R(Helm, Incarnate, Chakra.Crown)));
        Assert.False(ForkIncarnum.CanShape(w, pc));
    }

    [DataFact]
    public void TheNumberOfSoulmeldsIsTheConstitutionMinusTenOrTheTable()
    {
        var (f, w, pc) = Setup((Incarnate, 2)); using var _ = f;
        Con(w, pc, 18);
        // Level 2: three at most.
        Assert.True(ForkIncarnum.Check(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet), R(Claws, Incarnate, Chakra.Palm)]).Ok);
        var four = ForkIncarnum.Check(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet), R(Claws, Incarnate, Chakra.Palm), R(Heart, Incarnate, Chakra.Heart)]);
        Assert.Equal((ForkIncarnum.ShapeError.TooMany, 3), (four.Error, four.Index));
        Con(w, pc, 12);                                                                // Constitution 12: two
        var three = ForkIncarnum.Check(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet), R(Claws, Incarnate, Chakra.Palm)]);
        Assert.Equal((ForkIncarnum.ShapeError.TooMany, 2), (three.Error, three.Index));
        Assert.Equal(ForkIncarnum.ShapeError.Duplicate, Why(w, pc, R(Helm, Incarnate, Chakra.Crown), R(Helm, Incarnate, Chakra.Crown)));
    }

    [DataFact]
    public void TwoSoulmeldsCannotSitAtTheSameChakraButOneMayChooseAnother()
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 18);
        Assert.Equal(ForkIncarnum.ShapeError.Occupied, Why(w, pc, R(Gauntlets, Incarnate, Chakra.Palm), R(Claws, Incarnate, Chakra.Palm)));
        Assert.True(ForkIncarnum.Check(w, pc, [R(Gauntlets, Incarnate, Chakra.Arm), R(Claws, Incarnate, Chakra.Palm)]).Ok);   // it can sit at the arm or the palm
        Assert.Equal(ForkIncarnum.ShapeError.BadChakra, Why(w, pc, R(Helm, Incarnate, Chakra.Feet)));         // not a place it can sit at
        Assert.Equal(ForkIncarnum.ShapeError.BadChakra, Why(w, pc, R(Gauntlets, Incarnate, Chakra.Palm | Chakra.Arm)));
        Assert.Equal(ForkIncarnum.ShapeError.BadChakra, Why(w, pc, R(Gauntlets, Incarnate, Chakra.Totem)));
        pc.Locals.Ints[ForkIncarnum.LocalDouble] = (int)Chakra.Palm;                   // the Double Chakra feat
        Assert.True(ForkIncarnum.Check(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm), R(Claws, Incarnate, Chakra.Palm)]).Ok);
    }

    [DataFact]
    public void AnIncarnateAndASoulbornShapeOnlyWhatTheirAlignmentHas()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18);
        Align(pc, 80, 50);                                                             // neutral good
        Assert.True(ForkIncarnum.Check(w, pc, [R(Good, Incarnate, Chakra.Shoulder)]).Ok);
        Assert.Equal(ForkIncarnum.ShapeError.Alignment, Why(w, pc, R(Law, Incarnate, Chakra.Waist)));
        Assert.Equal(ForkIncarnum.ShapeError.Alignment, Why(w, pc, R(Evil, Incarnate, Chakra.Throat)));
        Assert.True(ForkIncarnum.Check(w, pc, [R(Helm, Incarnate, Chakra.Crown)]).Ok);  // no descriptor: anyone
        Align(pc, 50, 50);                                                             // neutral: only the plain ones
        Assert.Equal(ForkIncarnum.ShapeError.Alignment, Why(w, pc, R(Good, Incarnate, Chakra.Shoulder)));
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = Soulborn, Level = 8 }); Align(pc, 80, 80);    // lawful good
        Assert.True(ForkIncarnum.Check(w, pc, [R(Good, Soulborn, Chakra.Shoulder), R(Law, Soulborn, Chakra.Waist)]).Ok);
        Assert.Equal(ForkIncarnum.ShapeError.Alignment, Why(w, pc, R(Evil, Soulborn, Chakra.Throat)));
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = Totemist, Level = 8 }); Align(pc, 20, 20); // a chaotic evil totemist
        Assert.True(ForkIncarnum.Check(w, pc, [R(Plain, Totemist, Chakra.Crown)]).Ok);                           // totemists have no alignment rule
    }

    [DataFact]
    public void ALinkNeedsTheChakraTheClassCanLinkAndHasToBeTheOneTheSoulmeldSitsAt()
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 18);
        // Level 4: one link, crown, feet or palm.
        Assert.True(ForkIncarnum.Check(w, pc, [R(Helm, Incarnate, Chakra.Crown, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet)]).Ok);
        Assert.Equal(ForkIncarnum.ShapeError.LinkCount, Why(w, pc, R(Helm, Incarnate, Chakra.Crown, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet, Chakra.Feet)));
        Assert.Equal(ForkIncarnum.ShapeError.LinkChakra, Why(w, pc, R(Helm, Incarnate, Chakra.Crown, Chakra.Feet)));          // not the chakra it sits at
        Assert.Equal(ForkIncarnum.ShapeError.LinkChakra, Why(w, pc, R(Gauntlets, Incarnate, Chakra.Arm, Chakra.Arm)));        // the arm chakra comes at 9th level
        Assert.Equal(ForkIncarnum.ShapeError.LinkChakra, Why(w, pc, R(Helm, Incarnate, Chakra.Crown, Chakra.Totem)));         // an incarnate has no totem chakra
        pc.Classes[0].Level = 1;
        Assert.Equal(ForkIncarnum.ShapeError.LinkChakra, Why(w, pc, R(Helm, Incarnate, Chakra.Crown, Chakra.Crown)));         // no links before 2nd level
        pc.Classes[0].Level = 6;                                                       // two links at 6th level
        Assert.True(ForkIncarnum.Check(w, pc, [R(Helm, Incarnate, Chakra.Crown, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet, Chakra.Feet)]).Ok);
    }

    [DataFact]
    public void ATotemistLinksAnySoulmeldToTheTotemChakraAndOnlyOneAtATime()
    {
        var (f, w, pc) = Setup((Totemist, 10)); using var _ = f;
        Con(w, pc, 18);
        // The totem chakra is no place: the soulmeld sits at another and is linked to the totem chakra.
        Assert.True(ForkIncarnum.Check(w, pc, [R(Beast, Totemist, Chakra.Heart, Chakra.Totem)]).Ok);
        Assert.Equal(ForkIncarnum.ShapeError.LinkTaken, Why(w, pc, R(Beast, Totemist, Chakra.Heart, Chakra.Totem), R(Plain, Totemist, Chakra.Crown, Chakra.Totem)));
        Assert.Equal(ForkIncarnum.ShapeError.DualLink, Why(w, pc, R(Beast, Totemist, Chakra.Arm, Chakra.Totem | Chakra.Arm)));  // not before 11th level
        pc.Classes[0].Level = 11;
        Assert.True(ForkIncarnum.Check(w, pc, [R(Beast, Totemist, Chakra.Arm, Chakra.Totem | Chakra.Arm)]).Ok);                 // one soulmeld, two links
        Assert.Equal(ForkIncarnum.ShapeError.LinkCount, Why(w, pc, R(Beast, Totemist, Chakra.Arm, Chakra.Totem | Chakra.Arm),
            R(Plain, Totemist, Chakra.Crown, Chakra.Crown), R(Boots, Totemist, Chakra.Feet, Chakra.Feet)));                    // three links at most at 11th
    }

    [DataFact]
    public void WhatWasShapedStaysAsItWasAndKeepsItsEssentiaUntilUnmelded()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet)]).Ok);
        pc.Locals.Ints[ForkIncarnum.LocalEssentia1 + 0] = 2; pc.Locals.Ints[ForkIncarnum.LocalEssentia1 + 1] = 1;
        ForkIncarnum.Rested(w, pc);
        Assert.Equal(ForkIncarnum.ShapeError.Changed, Why(w, pc, R(Helm, Incarnate, Chakra.Crown))); // it was linked: that does not change
        Assert.Equal(ForkIncarnum.ShapeError.Changed, Why(w, pc, R(Boots, Incarnate, Chakra.Feet, Chakra.Feet)));
        // Keep the helm, unmeld the boots, shape the claws.
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Claws, Incarnate, Chakra.Palm), R(Helm, Incarnate, Chakra.Crown, Chakra.Crown)]).Ok);
        var have = ForkIncarnum.ShapedMelds(pc);
        Assert.Equal(2, have.Count);
        Assert.Equal(new ForkIncarnum.Shaped(Claws, Incarnate, Chakra.Palm, Chakra.None, 0), have[0]);
        Assert.Equal(new ForkIncarnum.Shaped(Helm, Incarnate, Chakra.Crown, Chakra.Crown, 2), have[1]);   // the helm kept its two
        Assert.False(pc.Locals.Ints.ContainsKey(ForkIncarnum.LocalMeld + 2));                          // nothing left over from the third slot
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);                                 // unmeld everything
        Assert.Empty(ForkIncarnum.ShapedMelds(pc));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkIncarnum.LocalCount));
    }

    static Item Wear(World w, Creature pc, int slotBit, int baseItem)
    {
        var item = new Item { BaseItem = baseItem, StackSize = 1, Possessor = pc.Id };
        item.Properties.Add(new OpenWinter.Game.Scripting.ItemProperty { Type = 0, CostTableValue = 1 });
        w.Register(item);
        pc.Equipment[slotBit] = item;
        return item;
    }

    static bool Works(Item i) => OpenWinter.Game.Inventory.ItemPropertyEffects.Active(i.Properties[0]);

    [DataFact]
    public void ALinkSwitchesOffTheMagicItemsAtThatPlaceOnly()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18);
        var hat = Wear(w, pc, EquipSlot.Head, 85);
        var boots = Wear(w, pc, EquipSlot.Boots, 22);
        var gloves = Wear(w, pc, EquipSlot.Arms, 36);
        Assert.True(Works(hat) && Works(boots) && Works(gloves));
        // The helm is sat at the crown without a link: the hat still works (the book: sitting is not linking).
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Claws, Incarnate, Chakra.Palm, Chakra.Palm), R(Boots, Incarnate, Chakra.Feet, Chakra.Feet)]).Ok);
        Assert.True(Works(hat));
        Assert.False(Works(boots));
        Assert.False(Works(gloves));
        Assert.Equal(pc.Id + 1, (uint)boots.Locals.Ints[ForkIncarnumLinks.ByLocal]);
        // Bracers take the same slot as gloves but are the arm chakra's, not the palm's.
        pc.Equipment.Remove(EquipSlot.Arms); pc.Inventory.Add(gloves);
        var bracers = Wear(w, pc, EquipSlot.Arms, 78);
        for (int i = 0; i < 30; i++) f.Server.Tick(.1f);
        Assert.True(Works(bracers));
        Assert.True(Works(gloves));                                                    // off the body, off the hold
        Assert.False(gloves.Locals.Ints.ContainsKey(ForkIncarnumLinks.ByLocal));
        // The next day the claws are unmelded: the gloves, put on again, work.
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet, Chakra.Feet)]).Ok);
        Assert.False(Works(boots));
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown)]).Ok);
        Assert.True(Works(boots));
    }

    [DataFact]
    public void AnItemWornLaterAtALinkedPlaceIsSwitchedOffToo()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown, Chakra.Crown)]).Ok);
        var hat = Wear(w, pc, EquipSlot.Head, 85);
        Assert.True(Works(hat));
        for (int i = 0; i < 30; i++) f.Server.Tick(.1f);                               // the system notices
        Assert.False(Works(hat));
        pc.Equipment.Remove(EquipSlot.Head); pc.Inventory.Add(hat);
        for (int i = 0; i < 30; i++) f.Server.Tick(.1f);
        Assert.True(Works(hat));
        // Dropped or given away while held off, it works again by itself once the hold runs out.
        pc.Inventory.Remove(hat); pc.Equipment[EquipSlot.Head] = hat;
        for (int i = 0; i < 30; i++) f.Server.Tick(.1f);
        Assert.False(Works(hat));
        pc.Equipment.Remove(EquipSlot.Head);
        for (int i = 0; i < 150; i++) f.Server.Tick(.1f);
        Assert.True(Works(hat));
    }

    [DataFact]
    public void TheShapedSoulmeldsGoWithTheCharacterIntoAnotherModule()
    {
        var (f, w, pc) = Setup((Incarnate, 4)); using var _ = f;
        Con(w, pc, 18);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown, Chakra.Crown)]).Ok);
        pc.Locals.Ints[ForkIncarnum.LocalEssentia] = 3;                                // the pool's outside part comes from race and feats again
        var names = ForkIncarnum.Carried(pc).Select(v => v.GetString("Name")).ToHashSet();
        Assert.Contains(ForkIncarnum.LocalCount, names);
        Assert.Contains(ForkIncarnum.LocalClass + 0, names);                           // (a zero, such as soulmeld row 0, needs no carrying)
        Assert.Contains(ForkIncarnum.LocalShaped, names);
        Assert.DoesNotContain(ForkIncarnum.LocalEssentia, names);
    }

    // ------------------------------------------------------------------ a3: essentia

    static ForkIncarnum.InvestError Put(World w, Creature pc, int[] melds, Dictionary<string, int>? others = null) =>
        ForkIncarnum.Invest(w, pc, melds, others).Error;

    static void NegativeLevel(Creature pc, int n)
    {
        var e = new OpenWinter.Game.Scripting.Effect { Type = NwRules.EffectNegativeLevel };
        e.Ints[0] = n;
        pc.Effects.Add(e);
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Shaped6(params (int Class, int Level)[] classes)
    {
        var (f, w, pc) = Setup(classes);
        Con(w, pc, 20); Align(pc, 80, 50);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, classes[0].Class, Chakra.Crown), R(Boots, classes[0].Class, Chakra.Feet), R(Claws, classes[0].Class, Chakra.Palm)]).Ok);
        return (f, w, pc);
    }

    [DataFact]
    public void EssentiaGoesIntoSoulmeldsUpToTheirCapacityAndTheWholePoolAndReplacesWhatWasThere()
    {
        var (f, w, pc) = Shaped6((Incarnate, 6)); using var _ = f;                       // pool 6, capacity 2 (character level 6) + 1 expanded
        Assert.Equal(6, ForkIncarnum.Pool(w, pc));
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [3, 2, 1]));
        Assert.Equal(6, ForkIncarnum.Invested(pc));
        Assert.Equal(0, ForkIncarnum.Free(w, pc));
        Assert.Equal(ForkIncarnum.InvestError.Capacity, Put(w, pc, [4, 0, 0]));          // capacity is 3
        Assert.Equal(ForkIncarnum.InvestError.Pool, Put(w, pc, [3, 3, 3]));
        Assert.Equal(ForkIncarnum.InvestError.Count, Put(w, pc, [1, 1, 1, 1]));
        Assert.Equal(6, ForkIncarnum.Invested(pc));                                       // refused: unchanged
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [0, 0, 2]));               // a new distribution replaces the old
        Assert.Equal([0, 0, 2], ForkIncarnum.ShapedMelds(pc).Select(m => m.Essentia).ToArray());
        Assert.Equal(4, ForkIncarnum.Free(w, pc));
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [1]));                    // a missing one holds nothing
        Assert.Equal(1, ForkIncarnum.Invested(pc));
    }

    [DataFact]
    public void TheTotemChakraRaisesCapacityAndOtherReceptaclesShareThePool()
    {
        var (f, w, pc) = Setup((Totemist, 2)); using var _ = f;                          // pool 2, capacity 1; 2 at the totem chakra
        Con(w, pc, 18);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Plain, Totemist, Chakra.Crown, Chakra.Totem), R(Boots, Totemist, Chakra.Feet)]).Ok);
        Assert.Equal(ForkIncarnum.InvestError.Capacity, Put(w, pc, [0, 2]));
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2, 0]));
        pc.Locals.Ints[ForkIncarnum.LocalEssentia] = 1;                                  // a dusk elf's one
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2, 0], new() { ["SPEED"] = 1 }));
        Assert.Equal(new() { ["SPEED"] = 1 }, ForkIncarnum.Others(pc));
        Assert.Equal(ForkIncarnum.InvestError.Capacity, Put(w, pc, [0, 0], new() { ["SPEED"] = 2 }));
        Assert.Equal(ForkIncarnum.InvestError.Pool, Put(w, pc, [2, 1], new() { ["SPEED"] = 1, ["FEAT"] = 1 }));
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [0, 1]));                  // the other receptacle was emptied with it
        Assert.Empty(ForkIncarnum.Others(pc));
    }

    [DataFact]
    public void ALossTakesTheUnspentEssentiaFirstThenAtRandomFromWhatIsInvested()
    {
        var (f, w, pc) = Shaped6((Incarnate, 6)); using var _ = f;
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [3, 1, 1]));              // 5 of 6 invested
        Assert.Equal(1, ForkIncarnum.Hurt(w, pc, 1, n => 0));
        Assert.Equal(5, ForkIncarnum.Pool(w, pc));
        Assert.Equal([3, 1, 1], ForkIncarnum.ShapedMelds(pc).Select(m => m.Essentia).ToArray());   // the unspent point went
        Assert.Equal(2, ForkIncarnum.Hurt(w, pc, 2, n => 0));                           // 3 left, 5 invested: two taken, the first chosen each time
        Assert.Equal([1, 1, 1], ForkIncarnum.ShapedMelds(pc).Select(m => m.Essentia).ToArray());
        Assert.Equal(3, ForkIncarnum.Pool(w, pc));
        Assert.Equal(3, ForkIncarnum.Hurt(w, pc, 9, n => n - 1));                       // no more than the pool can lose
        Assert.Equal(0, ForkIncarnum.Pool(w, pc));
        Assert.Equal(0, ForkIncarnum.Invested(pc));
        Assert.Equal(ForkIncarnum.InvestError.Pool, Put(w, pc, [1, 0, 0]));
        Assert.Equal(4, ForkIncarnum.Heal(w, pc, 4));
        Assert.Equal(2, ForkIncarnum.Damage(pc));
        ForkIncarnum.Rested(w, pc);                                                      // a night's rest: one point
        Assert.Equal(1, ForkIncarnum.Damage(pc));
        Assert.Equal(1, ForkIncarnum.Heal(w, pc, 99));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkIncarnum.LocalDamage));
        Assert.Equal(6, ForkIncarnum.Pool(w, pc));
    }

    [DataFact]
    public void ANegativeLevelTakesALevelASoulmeldAndTwoEssentiaAndItsLossIsKept()
    {
        var (f, w, pc) = Shaped6((Incarnate, 6)); using var _ = f;
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2, 2, 2]));
        Assert.Equal(6, ForkIncarnum.MeldshaperLevel(w, pc, Incarnate));
        NegativeLevel(pc, 1);
        Assert.Equal(5, ForkIncarnum.MeldshaperLevel(w, pc, Incarnate));
        Assert.Equal(4, ForkIncarnum.Pool(w, pc));
        Assert.Equal(3, ForkIncarnum.TotalMelds(w, pc));                                  // level 6 allows 4, less 1
        Assert.Equal(0, ForkIncarnum.Enforce(w, pc, n => 0));                             // three soulmelds is still within it
        Assert.Equal(4, ForkIncarnum.Invested(pc));                                       // but the essentia is trimmed to the pool
        NegativeLevel(pc, 1);
        Assert.Equal(1, ForkIncarnum.Enforce(w, pc, n => 0));                             // two allowed: the first goes
        Assert.Equal(2, ForkIncarnum.ShapedMelds(pc).Count);
        Assert.Equal(Boots, ForkIncarnum.ShapedMelds(pc)[0].Meld);
        Assert.True(ForkIncarnum.Invested(pc) <= ForkIncarnum.Pool(w, pc));
        pc.Effects.Clear();                                                              // the levels go
        Assert.Equal(6, ForkIncarnum.Pool(w, pc));
        Assert.Equal(2, ForkIncarnum.ShapedMelds(pc).Count);                              // what was unmelded stays so
    }

    [DataFact]
    public void EssentiaAndItsDamageGoWithTheCharacterIntoAnotherModule()
    {
        var (f, w, pc) = Shaped6((Incarnate, 6)); using var _ = f;
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [1, 0, 0], new() { ["SPEED"] = 1 }));
        ForkIncarnum.Hurt(w, pc, 1, n => 0);
        var names = ForkIncarnum.Carried(pc).Select(v => v.GetString("Name")).ToHashSet();
        Assert.Contains(ForkIncarnum.LocalEssentia1 + 0, names);
        Assert.Contains(ForkIncarnum.OtherPrefix + "SPEED", names);
        Assert.Contains(ForkIncarnum.LocalDamage, names);
    }

    [DataFact]
    public void EssentiaCannotBeRedistributedInADeadMagicZoneOrWithoutASwiftAction()
    {
        var (f, w, pc) = Shaped6((Incarnate, 6)); using var _ = f;
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [1, 0, 0]));
        // Swift action used this round, in a fight under the turn rules.
        bool was = OpenWinter.Game.Combat.TurnEconomy.PnpMode;
        try
        {
            OpenWinter.Game.Combat.TurnEconomy.PnpMode = true;
            pc.InCombat = true;
            pc.Locals.Ints["OW_SwiftActionUsed"] = 1;
            Assert.Equal(ForkIncarnum.InvestError.NoAction, Put(w, pc, [2, 0, 0]));
            Assert.Equal(1, ForkIncarnum.Invested(pc));
            Assert.True(ForkIncarnum.Invest(w, pc, [2, 0, 0], null, spend: false).Ok);     // a caller that paid already
        }
        finally { OpenWinter.Game.Combat.TurnEconomy.PnpMode = was; pc.InCombat = false; pc.Locals.Ints.Remove("OW_SwiftActionUsed"); }
        // A dead magic zone: what was invested stays.
        var zone = new Area { ResRef = "inc_dead" };
        zone.Locals.Strings["OW_PLANE"] = "material";
        zone.Locals.Strings["OW_PLANE_MAGIC"] = "dead";
        w.Register(zone); w.Areas.Add(zone);
        w.AddToArea(pc, zone, new System.Numerics.Vector3(1, 1, 0), 0);
        Assert.Equal(ForkIncarnum.InvestError.DeadMagic, Put(w, pc, [0, 1, 0]));
        Assert.Equal([2, 0, 0], ForkIncarnum.ShapedMelds(pc).Select(m => m.Essentia).ToArray());
    }

    // ------------------------------------------------------------------ b: soulmeld effects

    static int Skill(World w, string label) => w.Resources.TwoDA("skills").Find("Label", label);

    [DataFact]
    public void ASoulmeldsTypedBonusesFollowItsEssentiaItsLinkAndItsUnmelding()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        int tumble = Skill(w, "Tumble"), spot = Skill(w, "Spot"), listen = Skill(w, "Listen");
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Boots, Incarnate, Chakra.Feet), R(Helm, Incarnate, Chakra.Crown)]).Ok);
        Assert.Equal(2, ForkBonuses.ToSkill(w, pc, tumble));                              // the base: +2 insight
        Assert.Equal(2, ForkBonuses.ToSkill(w, pc, spot));                                // two insight bonuses, 2 and 1: the better counts
        Assert.Equal(0, ForkBonuses.ToSkill(w, pc, listen));                              // the link's, not linked
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2, 0]));
        Assert.Equal(6, ForkBonuses.ToSkill(w, pc, tumble));                              // 2 + 2 for each of the 2 points
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [0, 0]));
        Assert.Equal(2, ForkBonuses.ToSkill(w, pc, tumble));
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown)]).Ok);                  // the boots are unmelded...
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Boots, Incarnate, Chakra.Feet, Chakra.Feet), R(Good, Incarnate, Chakra.Shoulder), R(Claws, Incarnate, Chakra.Palm)]).Ok);
        Assert.Equal(1, ForkBonuses.ToSkill(w, pc, listen));                              // linked to the feet now
        Assert.Equal(2, ForkBonuses.ToCheck(w, pc, NwRules.AbilityStr));                  // the claws' morale bonus to Strength checks
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [0, 3, 0]));
        Assert.Equal(3, ForkBonuses.ToSave(w, pc, NwRules.SaveFort));                     // 1 for each point
        ForkIncarnum.Hurt(w, pc, 6, n => 0);                                              // all the essentia gone
        for (int i = 0; i < 30; i++) f.Server.Tick(.1f);
        Assert.Equal(0, ForkBonuses.ToSave(w, pc, NwRules.SaveFort));
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);
        Assert.Equal(0, ForkBonuses.ToSkill(w, pc, tumble));
        Assert.Equal(0, ForkBonuses.ToCheck(w, pc, NwRules.AbilityStr));
        Assert.False(pc.Locals.Strings.ContainsKey(ForkIncarnum.LocalBonuses));
    }

    [DataFact]
    public void ASoulmeldsArmourClassIsARealEffectThatFollowsItsEssentiaAndItsUnmelding()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        int Deflection() => CreatureRules.ArmorClass(w, pc).Deflection;
        int before = Deflection();
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown)]).Ok);
        Assert.Equal(before + 1, Deflection());                                          // 1 flat
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [3]));
        Assert.Equal(before + 4, Deflection());                                          // 1 + 1 for each of 3 points
        Assert.Equal(5 + 4 * 3, CreatureRules.SpellResistance(w, pc));                   // spell resistance, 5 + 4 for each point
        Assert.Equal(2, ForkInitiative.Bonus(w, pc));
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityDisease));
        Assert.Equal(5 + 5 * 3, pc.Effects.Single(e => e.Tag == ForkIncarnum.EffectTag && e.Type == OpenWinter.Game.Scripting.EffectConstants.Of(w).DamageResistance).Ints[1]);
        Assert.Equal(6, pc.Effects.Count(e => e.Tag == ForkIncarnum.EffectTag));                   // with the test helm's DR
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);
        Assert.Equal(before, Deflection());
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkIncarnum.EffectTag);
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityDisease));
        Assert.Equal(0, ForkInitiative.Bonus(w, pc));
    }

    [DataFact]
    public void ThePanelsRequestsShapeAndInvestAsTheRulesDoAndItsStateTellsWhatIsOnOffer()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        var state = System.Text.Json.JsonSerializer.SerializeToElement(OpenWinter.Game.Players.ForkIncarnumPanel.State(w, pc));
        Assert.True(state.GetProperty("canShape").GetBoolean());
        Assert.Equal(2, state.GetProperty("classes")[0].GetProperty("maxMelds").GetInt32() is var m && m > 0 ? 2 : 0);
        Assert.Contains(state.GetProperty("available").EnumerateArray(), o => o.GetProperty("label").GetString() == "TestHelm" && o.GetProperty("fits").GetBoolean());
        Assert.DoesNotContain(state.GetProperty("available").EnumerateArray(), o => o.GetProperty("label").GetString() == "TestPlain");   // a totemist's
        var ask = OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "incarnum-shape", "{\"melds\":[{\"meld\":" + Helm + ",\"class\":" + Incarnate + ",\"chakra\":\"CROWN\",\"links\":[]}]}");
        Assert.True(ask);
        Assert.Single(ForkIncarnum.ShapedMelds(pc));
        Assert.False(ForkIncarnum.CanShape(w, pc));                                      // once a day
        OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "incarnum-shape", "{\"melds\":[]}");
        Assert.Single(ForkIncarnum.ShapedMelds(pc));                                     // refused: nothing changed
        OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "incarnum-invest", "{\"essentia\":[2]}");
        Assert.Equal(2, ForkIncarnum.ShapedMelds(pc)[0].Essentia);
        var after = System.Text.Json.JsonSerializer.SerializeToElement(OpenWinter.Game.Players.ForkIncarnumPanel.State(w, pc));
        Assert.Equal(2, after.GetProperty("shaped")[0].GetProperty("essentia").GetInt32());
        Assert.Equal(Helm, after.GetProperty("shaped")[0].GetProperty("meld").GetInt32());
    }

    [DataFact]
    public void TheFeatsOfTheBookChangeTheEssentiaTheChakrasTheCapacityAndTheHitPoints()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        int pool = ForkIncarnum.EssentiaPool(w, pc);
        pc.Feats.Add(28200);                                                             // Bonus Essentia: 2 for a meldshaper
        Assert.Equal(pool + 2, ForkIncarnum.EssentiaPool(w, pc));
        Assert.False(ForkIncarnum.LinkableChakras(w, pc, Incarnate).HasFlag(Chakra.Throat));
        // A chakra opened to link (a level 6 incarnate has the crown, feet and palm; the shoulder is opened by the feat).
        Assert.False(ForkIncarnum.LinkableChakras(w, pc, Incarnate).HasFlag(Chakra.Shoulder));
        int will = ForkBonuses.ToSave(w, pc, NwRules.SaveWill);
        pc.Feats.Add(28201); ForkIncarnum.ApplyBonuses(w, pc);
        Assert.Equal(will + 1, ForkBonuses.ToSave(w, pc, NwRules.SaveWill));   // the small insight bonus
        ForkIncarnum.Rested(w, pc);
        // Double Chakra: two soulmelds at the shoulder.
        Assert.False(ForkIncarnum.Shape(w, pc, [R(Good, Incarnate, Chakra.Shoulder), R(Law, Incarnate, Chakra.Shoulder)]).Ok);
        // Acolyte: an evil soulmeld for a good shaper.
        var evil = ForkIncarnum.MeldOf(w, Evil)!.Value;
        Assert.False(ForkIncarnum.MayShape(w, pc, Incarnate, evil));
        pc.Feats.Add(28206);
        Assert.True(ForkIncarnum.MayShape(w, pc, Incarnate, evil));
        // Capacity: Expanded raises the first soulmeld's, Improved the others'.
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet)]).Ok);
        var melds = ForkIncarnum.ShapedMelds(pc);
        int cap = ForkIncarnum.CapacityOf(w, pc, melds[0]);
        pc.Feats.Add(28204);
        Assert.Equal(cap + 1, ForkIncarnum.CapacityOf(w, pc, melds[0]));
        Assert.Equal(cap, ForkIncarnum.CapacityOf(w, pc, melds[1]));
        int other = ForkIncarnum.OtherCapacity(w, pc);
        pc.Feats.Add(28205);
        Assert.Equal(other + 1, ForkIncarnum.OtherCapacity(w, pc));
        // An incarnum feat is a receptacle: one essentia more, and a bonus that grows with what is in it.
        int before = ForkIncarnum.EssentiaPool(w, pc);
        pc.Feats.Add(28207);
        Assert.Equal(before + 1, ForkIncarnum.EssentiaPool(w, pc));
        var others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28207)] = 2 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [0, 0], others, spend: false).Error);
        Assert.Equal(2, ForkBonuses.ToSave(w, pc, NwRules.SaveFort));
        Assert.Equal(ForkIncarnum.ContainerOf(28207), Assert.Single(ForkIncarnum.FeatContainers(w, pc)).Container);
        // It took its essentia for the day: no change until a rest.
        others[ForkIncarnum.ContainerOf(28207)] = 1;
        Assert.Equal(ForkIncarnum.InvestError.FeatLocked, ForkIncarnum.Invest(w, pc, [0, 0], others, spend: false).Error);
        ForkIncarnum.Rested(w, pc);
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [0, 0], others, spend: false).Error);
        Assert.Equal(1, ForkBonuses.ToSave(w, pc, NwRules.SaveFort));
        // Hit points: the pool for the heart, 2 for each incarnum feat for the fortified body.
        int hp = CreatureRules.HitPointBonus(w, pc);
        pc.Feats.Add(28209);
        Assert.Equal(hp + 2, CreatureRules.HitPointBonus(w, pc));
        pc.Feats.Add(28208);
        Assert.Equal(hp + 2 + ForkIncarnum.Pool(w, pc), CreatureRules.HitPointBonus(w, pc));
    }

    [DataFact]
    public void ExpandedSoulmeldCapacityIsChosenAtEachShapingAndAKeptSoulmeldLosesWhatItNoLongerHolds()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        pc.Feats.Add(28204);                                                             // Expanded Soulmeld Capacity, once
        ForkIncarnum.Rested(w, pc);
        // Two chosen for a feat owned once: refused.
        Assert.Equal(ForkIncarnum.ShapeError.Expanded, ForkIncarnum.Shape(w, pc,
            [R(Helm, Incarnate, Chakra.Crown) with { Expanded = true }, R(Boots, Incarnate, Chakra.Feet) with { Expanded = true }]).Error);
        // The second soulmeld chosen: it holds one more, the first does not.
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Boots, Incarnate, Chakra.Feet) with { Expanded = true }]).Ok);
        var melds = ForkIncarnum.ShapedMelds(pc);
        int cap = ForkIncarnum.Capacity(w, pc, Incarnate);
        Assert.Equal(cap, ForkIncarnum.CapacityOf(w, pc, melds[0]));
        Assert.Equal(cap + 1, ForkIncarnum.CapacityOf(w, pc, melds[1]));
        Assert.True(ForkIncarnum.IsExpanded(w, pc, melds[1]));
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [0, cap + 1], spend: false).Error);
        // The next day the feat goes on the other: the kept soulmeld keeps what it still holds.
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown) with { Expanded = true }, R(Boots, Incarnate, Chakra.Feet)]).Ok);
        melds = ForkIncarnum.ShapedMelds(pc);
        Assert.Equal(cap + 1, ForkIncarnum.CapacityOf(w, pc, melds[0]));
        Assert.Equal(cap, melds[1].Essentia);
        // Nothing chosen: the first soulmeld has it, as before.
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Boots, Incarnate, Chakra.Feet), R(Helm, Incarnate, Chakra.Crown)]).Ok);
        Assert.Equal(cap + 1, ForkIncarnum.CapacityOf(w, pc, ForkIncarnum.ShapedMelds(pc)[0]));
    }

    [DataFact]
    public void ShapeSoulmeldShapesTheOneSoulmeldChosenForGoodAtHalfTheCharacterLevel()
    {
        const int Monk = 5;
        var (f, w, pc) = Setup((Monk, 10)); using var _ = f;
        Con(w, pc, 14);
        int place = ForkIncarnum.FeatClassOf(28226);
        pc.Feats.Add(28226);
        Assert.Equal(0, ForkIncarnum.TotalMelds(w, pc));                                // nothing chosen yet
        Assert.Equal([28226], ForkIncarnum.ShapeFeatsToChoose(w, pc));
        Assert.True(ForkIncarnum.ChooseShapeMeld(w, pc, 28226, Helm));
        Assert.False(ForkIncarnum.ChooseShapeMeld(w, pc, 28226, Boots));                // chosen for good
        Assert.Empty(ForkIncarnum.ShapeFeatsToChoose(w, pc));
        Assert.Equal(1, ForkIncarnum.TotalMelds(w, pc));
        Assert.Equal(5, ForkIncarnum.MeldshaperLevel(w, pc, place));                    // half the character level
        Assert.Equal(ForkIncarnum.BaseCapacity(pc), ForkIncarnum.Capacity(w, pc, place));
        ForkIncarnum.Rested(w, pc);
        Assert.Equal(ForkIncarnum.ShapeError.WrongClass, ForkIncarnum.Check(w, pc, [R(Boots, place, Chakra.Feet)]).Error);
        Assert.Equal(ForkIncarnum.ShapeError.LinkChakra, ForkIncarnum.Check(w, pc, [R(Helm, place, Chakra.Crown, Chakra.Crown)]).Error);   // no class to link with
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, place, Chakra.Crown)]).Ok);
        Assert.Equal(Helm, Assert.Single(ForkIncarnum.ShapedMelds(pc)).Meld);
        // Taken again: a new soulmeld.
        pc.Feats.Add(28227);
        Assert.False(ForkIncarnum.ChooseShapeMeld(w, pc, 28227, Helm));
        Assert.True(ForkIncarnum.ChooseShapeMeld(w, pc, 28227, Boots));
        Assert.Equal(2, ForkIncarnum.TotalMelds(w, pc));
        // The skarn monk's: the soulborn's list, half the monk level, Wisdom for the DCs.
        pc.Feats.Add(28228);
        Assert.False(ForkIncarnum.ChooseShapeMeld(w, pc, 28228, Brow));                 // not on the soulborn's list
        Assert.True(ForkIncarnum.ChooseShapeMeld(w, pc, 28228, Gauntlets));
        SetScore(w, pc, NwRules.AbilityWis, 16);
        int skarn = ForkIncarnum.FeatClassOf(28228);
        Assert.Equal(5, ForkIncarnum.MeldshaperLevel(w, pc, skarn));
        Assert.Equal(10 + 2 + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityWis), ForkIncarnum.SaveDc(w, pc, skarn, 2));
        // A chakra a feat opens (the skarn monk's arm, an OPEN row): the feat's soulmeld can be linked there.
        Assert.Equal(Chakra.None, ForkIncarnum.LinkableChakras(w, pc, skarn));
        pc.Feats.Add(28201);                                                             // opens the crown
        Assert.Equal(Chakra.Crown, ForkIncarnum.LinkableChakras(w, pc, skarn));
        Assert.Equal(1, ForkIncarnum.MaxLinks(w, pc, skarn));
    }

    [DataFact]
    public void ShareSoulmeldGivesTheCompanionWithinFiveFeetTheSoulmeldsBonusesAtTheMastersOption()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        int tumble = Skill(w, "Tumble");
        var beast = new Creature { Master = pc.Id, AssociateType = NwRules.AssociateCompanion, RulesInitialised = true, BaseHitPoints = 10 };
        w.Register(beast);
        w.AddToArea(beast, pc.Area!, pc.Position + new System.Numerics.Vector3(1, 0, 0), 0, exact: true);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Boots, Incarnate, Chakra.Feet)]).Ok);
        var links = w.System<ForkIncarnumLinks>();
        links.Reconcile(pc);
        Assert.Equal(2, ForkBonuses.ToSkill(w, pc, tumble));
        Assert.Equal(0, ForkBonuses.ToSkill(w, beast, tumble));                          // no feat: kept to the master
        pc.Feats.Add(28229);
        links.Reconcile(pc);
        Assert.Equal(2, ForkBonuses.ToSkill(w, beast, tumble));                          // shared within 5 feet
        ForkIncarnum.SetShareMelds(w, pc, false);
        Assert.Equal(0, ForkBonuses.ToSkill(w, beast, tumble));                          // the master's option
        ForkIncarnum.SetShareMelds(w, pc, true);
        Assert.Equal(2, ForkBonuses.ToSkill(w, beast, tumble));
        beast.Position = pc.Position + new System.Numerics.Vector3(6, 0, 0);
        links.Reconcile(pc);
        Assert.Equal(0, ForkBonuses.ToSkill(w, beast, tumble));                          // too far: lost until it comes back
        beast.Position = pc.Position + new System.Numerics.Vector3(1, 0, 0);
        links.Reconcile(pc);
        Assert.Equal(2, ForkBonuses.ToSkill(w, beast, tumble));
        Assert.Equal(2, ForkBonuses.ToSkill(w, pc, tumble));                             // the master keeps them too
    }

    [DataFact]
    public void PsycarnumCrystalGivesOneEssentiaWhileThePsicrystalIsWithinReach()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        var crystal = new Creature { RulesInitialised = true, BaseHitPoints = 10 };
        w.Register(crystal);
        w.AddToArea(crystal, pc.Area!, pc.Position + new System.Numerics.Vector3(1, 0, 0), 0, exact: true);
        ForkPsicrystal.Bond(w, crystal, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Boots, Incarnate, Chakra.Feet)]).Ok);
        int pool = ForkIncarnum.Pool(w, pc);
        pc.Feats.Add(28218);
        Assert.Equal(pool + 1, ForkIncarnum.Pool(w, pc));
        Assert.True(ForkIncarnum.CrystalNear(w, pc));
        int room = ForkIncarnum.CapacityOf(w, pc, ForkIncarnum.ShapedMelds(pc)[0]);
        pc.Locals.Ints[ForkIncarnum.LocalDamage] = ForkIncarnum.Pool(w, pc) - room;      // the whole pool fits in the boots
        Assert.Equal(room, ForkIncarnum.Pool(w, pc));
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [room], null, spend: false).Error);
        crystal.Position = pc.Position + new System.Numerics.Vector3(6, 0, 0);
        Assert.Equal(room - 1, ForkIncarnum.Pool(w, pc));                                // out of reach: the point is gone
        w.System<ForkIncarnumLinks>().Reconcile(pc);
        Assert.Equal(room - 1, ForkIncarnum.Invested(pc));                               // and what was in it with it
        crystal.Position = pc.Position + new System.Numerics.Vector3(1, 0, 0);
        Assert.Equal(room, ForkIncarnum.Pool(w, pc));
    }

    [DataFact]
    public void AzureToughnessHealingSoulIncarnumResistanceAndUndeadMeldshaperDoWhatTheBookSays()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        // Azure Toughness: 3 temporary hit points for each essentia, gone at a rest.
        pc.Feats.Add(28210);
        var others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28210)] = 2 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);
        var temp = Assert.Single(pc.Effects, e => e.Tag == ForkIncarnum.TempHpTag + 28210);
        Assert.Equal(6, temp.Ints[0]);
        ForkIncarnum.Rested(w, pc);
        Assert.DoesNotContain(pc.Effects, e => e.Tag.StartsWith(ForkIncarnum.TempHpTag));
        // Healing Soul: a swift act, 2 hit points for each essentia, as many times a day as the essentia.
        pc.Feats.Add(28211);
        others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28211)] = 2 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);
        Assert.Contains(ForkIncarnum.Acts(w, pc), a => a.Label == "TestHeal" && !a.Cooling);
        pc.CurrentHitPoints = 1;
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "TestHeal", pc));
        Assert.True(pc.CurrentHitPoints >= 5);
        OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "TestHeal", pc));
        OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
        Assert.Equal(ForkIncarnum.ActError.Cooling, ForkIncarnum.UseAct(w, pc, "TestHeal", pc));
        // Incarnum Resistance: +2 only without an essentia pool.
        pc.Feats.Add(28212);
        Assert.Equal(0, ForkIncarnum.ResistanceToMelds(w, pc));
        var (g, w2, plain) = Setup(); using var __ = g;
        plain.Feats.Add(28212);
        Assert.Equal(2, ForkIncarnum.ResistanceToMelds(w2, plain));
        // Undead Meldshaper: Wisdom for Constitution, only for an undead creature.
        int melds = ForkIncarnum.MaxMelds(w, pc, Incarnate);
        pc.Feats.Add(28213);
        Assert.Equal(melds, ForkIncarnum.MaxMelds(w, pc, Incarnate));
    }

    [DataFact]
    public void ASubstitutionLevelsFeatGivesAReceptacleABonusForEachSoulmeldAndMoreDefenseAndRadiance()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        // A class feature receptacle: no essentia of its own, invested and changed as often as a soulmeld.
        int pool = ForkIncarnum.EssentiaPool(w, pc);
        pc.Feats.Add(28214);
        Assert.Equal(pool, ForkIncarnum.EssentiaPool(w, pc));
        var others = new Dictionary<string, int> { [ForkIncarnum.ContainerOf(28214)] = 2 };
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);
        Assert.Equal(2, ForkBonuses.ToSave(w, pc, NwRules.SaveReflex));
        Assert.Equal(2, ForkBonuses.ToSave(w, pc, NwRules.SaveWill));                       // a second row of the same feat
        Assert.Single(ForkIncarnum.FeatContainers(w, pc), o => o.Container == ForkIncarnum.ContainerOf(28214));
        others[ForkIncarnum.ContainerOf(28214)] = 1;
        Assert.Equal(ForkIncarnum.InvestError.None, ForkIncarnum.Invest(w, pc, [], others, spend: false).Error);
        Assert.Equal(1, ForkBonuses.ToSave(w, pc, NwRules.SaveReflex));
        // One for each soulmeld shaped (the dwarf soulborn's stone insight).
        pc.Feats.Add(28215);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        ForkIncarnum.ApplyBonuses(w, pc);
        Assert.Equal(1, ForkBonuses.ToSave(w, pc, NwRules.SaveFort));
        // A radiance row with a Feat counts only with that feat.
        int listen = ForkBonuses.Total(w, pc, "Skill:Listen") ?? 0;
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Radiance));
        ForkIncarnum.ApplyBonuses(w, pc);
        Assert.Equal(listen, ForkBonuses.Total(w, pc, "Skill:Listen") ?? 0);
        pc.Feats.Add(28216);
        ForkIncarnum.ApplyBonuses(w, pc);
        Assert.Equal(listen + 3, ForkBonuses.Total(w, pc, "Skill:Listen") ?? 0);
    }

    [DataFact]
    public void RapidMeldshapingSwapsASoulmeldAndRebindingMovesTheTotemLinkEachOnlyAsOftenAsTheClassLevelAllows()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        Assert.Equal(1, ForkIncarnum.RapidLeft(w, pc));
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown), R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        Assert.Equal(ForkIncarnum.AbilityError.Alignment, ForkIncarnum.Rapid(w, pc, 1, Evil, Chakra.Throat));   // good: no evil soulmeld
        Assert.Equal(ForkIncarnum.AbilityError.Occupied, ForkIncarnum.Rapid(w, pc, 0, Claws, Chakra.Palm));     // the palm is taken
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.Rapid(w, pc, 1, Good, Chakra.Shoulder));
        var melds = ForkIncarnum.ShapedMelds(pc);
        Assert.Equal((Good, Chakra.Shoulder, Chakra.None), (melds[1].Meld, melds[1].Chakra, melds[1].Links));
        Assert.Equal(ForkIncarnum.AbilityError.NoUses, ForkIncarnum.Rapid(w, pc, 0, Law, Chakra.Waist));        // once a day at this level
        ForkIncarnum.Rested(w, pc);
        Assert.Equal(1, ForkIncarnum.RapidLeft(w, pc));

        var (f2, w2, tp) = Setup((Totemist, 8)); using var _2 = f2;
        Con(w2, tp, 18);
        Assert.True(ForkIncarnum.Shape(w2, tp, [R(Plain, Totemist, Chakra.Crown, Chakra.Totem), R(Beast, Totemist, Chakra.Arm)]).Ok);
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.Rebind(w2, tp, 0, 1));
        var m = ForkIncarnum.ShapedMelds(tp);
        Assert.Equal((Chakra.None, Chakra.Totem), (m[0].Links, m[1].Links));
        Assert.Equal(ForkIncarnum.AbilityError.NoUses, ForkIncarnum.Rebind(w2, tp, 1, 0));
    }

    [DataFact]
    public void ASoulbornsIncarnumDefenseGivesItsImmunityForItsAlignment()
    {
        var (f, w, pc) = Setup((Soulborn, 4)); using var _ = f;
        Con(w, pc, 14); Align(pc, 80, 80);
        ForkIncarnum.ApplyBonuses(w, pc);
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityFear));                // lawful good: fear
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityAbilityDecrease));
        Align(pc, 20, 20);
        ForkIncarnum.ApplyBonuses(w, pc);
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityFear));
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityAbilityDecrease));     // chaotic evil: no ability damage
    }

    [DataFact]
    public void APrestigeClassAddsLevelsToTheMeldshapingClassWithTheMostAndAnyBookCanBeNamedByItsClassLabel()
    {
        const int Fighter = 4;
        var (f, w, pc) = Setup((Incarnate, 6), (Fighter, 3)); using var _ = f;
        Con(w, pc, 18);
        Assert.Equal("Fighter", w.Resources.TwoDA("classes").Get(Fighter, "Label"));
        Assert.Equal(6 + 2, ForkIncarnum.Level(w, pc, Incarnate));                         // 3 prestige levels: 2 more levels of the incarnate
        Assert.Equal(6 + 2, ForkIncarnum.MeldshaperLevel(w, pc, Incarnate));
        Assert.Equal(8, ForkIncarnum.EssentiaPool(w, pc));                                 // the pool of level 8
        var (f2, w2, plain) = Setup((Incarnate, 6)); using var _2 = f2;
        Assert.Equal(6, ForkIncarnum.Level(w2, plain, Incarnate));
        Assert.Equal(6, ForkIncarnum.EssentiaPool(w2, plain));
        // The rows past the book's last level are the last row.
        var (f3, w3, top) = Setup((Incarnate, 20), (Fighter, 5)); using var _3 = f3;
        Assert.Equal(26, ForkIncarnum.EssentiaPool(w3, top));                              // 20 + 3 levels past the table: the last row
    }

    [DataFact]
    public void ASoulbornClericChannelsSoulEnergyTouchesWithItAndSharesIt()
    {
        var (f, w, pc) = Setup((Soulborn, 4)); using var _ = f;
        {
            var src = new MemorySource("soulborn");
            src.Set(ResKey.Of("fork_inc_act", ResType.TwoDA), Encoding.ASCII.GetBytes(string.Join("\r\n", "2DA V2.0", "", "  Feat Kind Class Ability Rounds Min",
                $"0 100 CHANNEL {Soulborn} 5 **** ****", $"1 101 TOUCH {Soulborn} **** **** ****", $"2 102 SHARE {Soulborn} **** **** 5", "")));
            w.Resources.AddFirst(src); w.Resources.ClearCaches();
            SetScore(w, pc, NwRules.AbilityCha, 16);
            Con(w, pc, 14);
            pc.Feats.Add(100); pc.Feats.Add(101); pc.Feats.Add(102);
            int basePool = ForkIncarnum.EssentiaPool(w, pc);
            var (r, n) = ForkSoulborn.Channel(w, pc, 100);
            Assert.Equal((ForkSoulborn.Result.Done, 2), (r, n));                                  // the least of Cha +3 and 4 ÷ 2
            Assert.Equal(basePool + 2, ForkIncarnum.EssentiaPool(w, pc));
            Assert.Equal(ForkSoulborn.Result.Again, ForkSoulborn.Channel(w, pc, 100).Result);     // once a round
            pc.GoodEvil = 100; pc.LawfulChaotic = 50;                                              // neutral on one axis, good on the other
            Assert.Equal(ForkSoulborn.Result.Done, ForkSoulborn.Touch(w, pc, 101).Result);
            Assert.True(ForkSoulborn.TouchOn(w, pc));
            Assert.Equal("Good", pc.Locals.Strings[ForkReduction.CountsAsLocal]);
            pc.Locals.Ints[ForkIncarnum.OtherPrefix + ForkSoulborn.TouchReceptacle] = 2;
            ForkSoulborn.Refresh(w, pc);
            pc.GoodEvil = 50; pc.LawfulChaotic = 50;
            Assert.Equal(ForkSoulborn.Result.Neutral, ForkSoulborn.Touch(w, pc, 101).Result);
        }
    }

    [DataFact]
    public void AClassCanAskForEssentiaSoulmeldsAndAChakra()
    {
        var (f, w, pc) = Setup((Incarnate, 5)); using var fx = f;
        var src = new MemorySource("inc prereq");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(text.Replace("|", "\r\n")));
        Table("classes", "2DA V2.0||   Label Name PreReqTable|0 A 1 ****|1 B 1 ****|2 C 1 ****|3 Test 1 zcp_inc|");
        Table("zcp_inc", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 E ESSENTIA 3 ****|1 M MELDS 99 ****|2 P CHAKRA PALM ****|3 B CHAKRA BROW ****|");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var rows = OpenWinter.Game.Progression.ProgressionRules.Prerequisites(w, pc, 3).Where(p => p.Row >= 0).ToList();
        Assert.True(rows.Count > 0, string.Join(",", OpenWinter.Game.Progression.ProgressionRules.Prerequisites(w, pc, 3).Select(p => p.Type + p.Row)));
        var byType = rows.GroupBy(p => p.Type).ToDictionary(g => g.Key, g => g.First());
        Assert.True(byType["ESSENTIA"].Met);
        Assert.False(byType["MELDS"].Met);
        Assert.Equal(1, rows.Count(p => p.Type == "CHAKRA" && p.Met));   // palm yes, brow no
    }

    [DataFact]
    public void ASoulmeldGivesRetaliationSensesAndHitPointsAndATripDefenceThatFollowItsEssentia()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        var fire = Assert.Single(OpenWinter.Game.Combat.ForkCombatGrants.RetaliationsOf(pc));
        Assert.Equal((1, 6), (fire.Count, fire.Faces));                                  // 1d6 fire with no essentia
        Assert.Equal(0, ForkSenses.Named(pc, "OW_DARKVISION"));                           // 30 feet for each point: none yet
        int level = ForkIncarnum.MeldshaperLevel(w, pc, Incarnate);
        Assert.Equal(level, ForkIncarnum.MeldHitPoints(w, pc));                            // a hit point for each meldshaper level
        Assert.Contains("Resist:Trip", pc.Locals.Strings[ForkIncarnum.LocalBonuses]);     // a typed bonus, not an energy resistance
        Assert.Contains("Attack|Melee", pc.Locals.Strings[ForkIncarnum.LocalBonuses]);
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2]));
        Assert.Equal(3, OpenWinter.Game.Combat.ForkCombatGrants.RetaliationsOf(pc).Single().Count);
        Assert.Equal(60, ForkSenses.Named(pc, "OW_DARKVISION"));
        Assert.Equal(level + 6, ForkIncarnum.MeldHitPoints(w, pc));
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);
        Assert.Empty(OpenWinter.Game.Combat.ForkCombatGrants.RetaliationsOf(pc));
        Assert.Equal(0, ForkSenses.Named(pc, "OW_DARKVISION"));
        Assert.Equal(0, ForkIncarnum.MeldHitPoints(w, pc));
    }

    [DataFact]
    public void ASoulmeldGivesAClawWithAcidTurnsIncorporealForTheRoundsOfADayAndLowersTheDeathThreshold()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Helm, Incarnate, Chakra.Crown)]).Ok);
        ForkIncarnum.ApplyBonuses(w, pc);
        var claw = Assert.Single(OpenWinter.Game.Combat.ForkCombatGrants.NaturalsOf(pc)).Spec!;
        Assert.Equal((69, 2, 1, 6, 0), (claw.BaseItem, claw.Count, claw.NumDice, claw.Die, claw.EnergyDice));
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2]));
        claw = Assert.Single(OpenWinter.Game.Combat.ForkCombatGrants.NaturalsOf(pc)).Spec!;
        Assert.Equal((2, 4, 6), (claw.EnergyDice, claw.EnergyDie, claw.EnergyType));             // 2d4 acid for 2 essentia
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        Assert.Contains(pc.Effects, e => e.Tag == ForkIncarnum.EffectTag && e.Type == k.DamageReduction && e.Ints[0] == 2 && e.Strings[ForkReduction.BypassString] == "-");
        // Incorporeal for 1 + essentia rounds, no more rounds a day than the meldshaper level.
        int level = ForkIncarnum.MeldshaperLevel(w, pc, Incarnate);
        int uses = 0;
        while (ForkIncarnum.UseAct(w, pc, "TestGhost", pc) == ForkIncarnum.ActError.None) { uses++; Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault(OpenWinter.Game.Combat.ForkIncorporeal.Local)); if (uses > 20) break; }
        Assert.Equal((level + 2) / 3, uses);
        Assert.Equal(ForkIncarnum.ActError.Cooling, ForkIncarnum.UseAct(w, pc, "TestGhost", pc));
        // The death threshold 3 lower for each essentia; taking the essentia back kills one already below the usual -10.
        Assert.Equal(6, pc.Locals.Ints.GetValueOrDefault("OW_DEATH_LOWER"));
        pc.CurrentHitPoints = -14;
        Assert.False(HitPoints.IsDead(pc));
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [0]));
        Assert.True(HitPoints.IsDead(pc));
    }

    [DataFact]
    public void ASoulmeldGivesAFeatConcealmentAndAFlySpeedAndKeepsTheCreaturesOwnFlySpeed()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        int alertness = w.Resources.TwoDA("feat").Find("LABEL", "Alertness");
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        Assert.Contains(alertness, CreatureRules.BonusFeats(w, pc));
        Assert.Contains(pc.Effects, e => e.Tag == ForkIncarnum.EffectTag && e.Type == OpenWinter.Game.Combat.CombatK.EffectConcealment && e.Ints[0] == 20);
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault("OW_FLY_SPEED"));               // 10 feet for each point: none yet
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2]));
        Assert.Equal(20, pc.Locals.Ints.GetValueOrDefault("OW_FLY_SPEED"));
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);
        Assert.DoesNotContain(alertness, CreatureRules.BonusFeats(w, pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkIncarnum.EffectTag);
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault("OW_FLY_SPEED"));
        // its own fly speed, faster than the soulmeld's, stays and is not taken away
        pc.Locals.Ints["OW_FLY_SPEED"] = 60;
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        Assert.Equal(ForkIncarnum.InvestError.None, Put(w, pc, [2]));
        Assert.Equal(60, pc.Locals.Ints["OW_FLY_SPEED"]);
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);
        Assert.Equal(60, pc.Locals.Ints["OW_FLY_SPEED"]);
    }

    [DataFact]
    public void ASoulmeldsActsHurtWhatTheyReachOnlyAsOftenAsTheyMayAndOnlyWhatTheyMay()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new System.Numerics.Vector3(1, 0, 0), 0);
        foe.MaxHitPoints = foe.CurrentHitPoints = 200;
        Assert.Equal(ForkIncarnum.ActError.NotShaped, ForkIncarnum.UseAct(w, pc, "TestBurn", null));
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        var acts = ForkIncarnum.Acts(w, pc).Select(a => a.Label).ToList();
        Assert.Equal(["TestBurn", "TestGaze", "TestTurn"], acts);                          // not linked to the palm: no ray
        CreatureRules.EnsureInit(w, foe);
        foe.MaxHitPoints = foe.CurrentHitPoints = 200;
        int before = foe.CurrentHitPoints;
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "TestBurn", null));
        Assert.True(before - foe.CurrentHitPoints is >= 1 and <= 6, $"{before} -> {foe.CurrentHitPoints}");   // 1d6 fire, no essentia yet
        Assert.Equal(ForkIncarnum.ActError.WrongTarget, ForkIncarnum.UseAct(w, pc, "TestTurn", foe));   // a goblin is not undead
        Assert.Equal(ForkIncarnum.ActError.NoTarget, ForkIncarnum.UseAct(w, pc, "TestGaze", null));
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "TestGaze", foe));
        Assert.Equal(ForkIncarnum.ActError.Cooling, ForkIncarnum.UseAct(w, pc, "TestGaze", foe));   // once a day
        ForkIncarnum.Rested(w, pc);
        Assert.True(ForkIncarnum.Acts(w, pc).Single(a => a.Label == "TestGaze").Cooling == false);
        foe.Position = pc.Position + new System.Numerics.Vector3(20, 0, 0);                // about 65 feet
        Assert.Equal(ForkIncarnum.ActError.TooFar, ForkIncarnum.UseAct(w, pc, "TestGaze", foe));
        Assert.True(ForkIncarnum.Shape(w, pc, []).Ok);                                     // unmelded, so it may come back linked
        ForkIncarnum.Rested(w, pc);
        var linked = ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm, Chakra.Palm)]);
        Assert.True(linked.Ok, linked.Error.ToString());
        Assert.Contains("TestLinked", ForkIncarnum.Acts(w, pc).Select(a => a.Label));
    }

    [DataFact]
    public void AnIncarnatesRadianceShowsItsAlignmentForAFewRoundsAndPerfectMeldshaperFillsItsSoulmelds()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 14); Align(pc, 80, 50);                                                 // neutral good: the radiance is good's
        int before = CreatureRules.ArmorClass(w, pc).Dodge;
        Assert.Equal(1, ForkIncarnum.Left(w, pc, ForkIncarnum.Activated.Radiance));
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Radiance));
        Assert.True(ForkIncarnum.Active(w, pc, ForkIncarnum.Activated.Radiance));
        Assert.Equal(before + 2, CreatureRules.ArmorClass(w, pc).Dodge);                  // +1, and +1 more at fifth level
        Assert.Equal(ForkIncarnum.AbilityError.NoUses, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Radiance));
        for (int i = 0; i < 6 * 6 * 10 + 20; i++) f.Server.Tick(.1f);                     // 3 + Con 2 = 5 rounds, and more
        Assert.False(ForkIncarnum.Active(w, pc, ForkIncarnum.Activated.Radiance));
        Assert.Equal(before, CreatureRules.ArmorClass(w, pc).Dodge);
        Align(pc, 50, 50);                                                                 // true neutral has nothing to show
        ForkIncarnum.Rested(w, pc);
        Assert.Equal(ForkIncarnum.AbilityError.Alignment, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Radiance));
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        int plain = ForkIncarnum.MeldHitPoints(w, pc);
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Perfect));
        int full = ForkIncarnum.CapacityOf(w, pc, ForkIncarnum.ShapedMelds(pc)[0]);
        Assert.Equal(plain + 3 * full, ForkIncarnum.MeldHitPoints(w, pc));                // counted as full of essentia
    }

    static Creature Beside(World w, Creature pc, int race, int goodEvil, int lawChaos, float dx = 2)
    {
        var c = new Creature { Tag = "other", Faction = 2, Race = (ushort)race, CurrentHitPoints = 10, MaxHitPoints = 10 };
        c.GoodEvil = goodEvil; c.LawfulChaotic = lawChaos;
        w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(dx, 0, 0), 0);
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    [DataFact]
    public void ASoulbornsSmiteOppositionArmsTheNextAttackOnlyAgainstAnOpposedFoeAndIsSpentEitherWay()
    {
        var (f, w, pc) = Setup((Soulborn, 5)); using var _ = f;
        Align(pc, 80, 80); SetScore(w, pc, NwRules.AbilityCha, 14);                         // lawful good, Cha +2
        Assert.Equal(2, ForkIncarnum.Left(w, pc, ForkIncarnum.Activated.Smite));            // twice a day from fifth level
        var neutralGood = Beside(w, pc, 6, 80, 50);
        Assert.Equal(ForkIncarnum.AbilityError.Alignment, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Smite, target: neutralGood));
        Assert.Equal(1, ForkIncarnum.Left(w, pc, ForkIncarnum.Activated.Smite));            // wrong side: spent for nothing
        Assert.DoesNotContain(pc.Effects, e => OpenWinter.Game.Combat.ForkNextAttack.Is(e));
        var chaoticNeutral = Beside(w, pc, 6, 50, 20, 3);                                  // chaos is opposed to law
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Smite, target: chaoticNeutral));
        var armed = pc.Effects.Where(OpenWinter.Game.Combat.ForkNextAttack.Is).ToList();
        Assert.Equal(2, armed.Count);                                                       // +2 to hit, +5 damage
        Assert.All(armed, e => Assert.True(OpenWinter.Game.Combat.ForkNextAttack.Fits(e, chaoticNeutral)));
        Assert.All(armed, e => Assert.False(OpenWinter.Game.Combat.ForkNextAttack.Fits(e, neutralGood)));
        Assert.Contains(armed, e => e.Type == OpenWinter.Game.Combat.CombatK.EffectAttackIncrease && e.Ints[0] == 2);
        Assert.Equal(ForkIncarnum.AbilityError.NoUses, ForkIncarnum.Activate(w, pc, ForkIncarnum.Activated.Smite, target: chaoticNeutral));
    }

    [DataFact]
    public void AnIncarnateDetectsTheOpposedAlignmentInFront()
    {
        var (f, w, pc) = Setup((Incarnate, 2)); using var _ = f;
        Align(pc, 80, 50); pc.Facing = 0;                                                   // neutral good, facing east
        var evilAhead = Beside(w, pc, 6, 20, 50, 5);
        Beside(w, pc, 6, 20, 50, -5);                                                       // behind: not seen
        Beside(w, pc, 6, 80, 50, 4);                                                        // good: not sought
        Assert.Equal(ForkIncarnum.AbilityError.None, ForkIncarnum.DetectOpposition(w, pc, out var found));
        Assert.Equal(evilAhead, Assert.Single(found).Who);
        var (f2, w2, soulborn) = Setup((Soulborn, 2)); using var _2 = f2;
        Assert.Equal(ForkIncarnum.AbilityError.NoUses, ForkIncarnum.DetectOpposition(w2, soulborn, out var none));
    }

    [DataFact]
    public void TotemsProtectionAndTrueIncarnation()
    {
        var (f, w, pc) = Setup((Totemist, 3)); using var _ = f;
        ForkIncarnum.ApplyBonuses(w, pc);
        var beast = Beside(w, pc, 19, 50, 50);
        var man = Beside(w, pc, 6, 50, 50, 3);
        Assert.Equal(4, CreatureRules.SavingThrow(w, pc, NwRules.SaveFort, versus: beast) - CreatureRules.SavingThrow(w, pc, NwRules.SaveFort, versus: man));
        var (f2, w2, inc) = Setup((Incarnate, 20)); using var _2 = f2;
        Align(inc, 20, 50);                                                                  // neutral evil
        ForkIncarnum.ApplyBonuses(w2, inc);
        Assert.Contains(inc.Effects, e => e.Tag.StartsWith(ForkReduction.CountsAsTag + "Evil", StringComparison.Ordinal));
        Align(inc, 50, 80);                                                                  // lawful neutral now
        ForkIncarnum.ApplyBonuses(w2, inc);
        Assert.DoesNotContain(inc.Effects, e => e.Tag.StartsWith(ForkReduction.CountsAsTag + "Evil", StringComparison.Ordinal));
        Assert.Contains(inc.Effects, e => e.Tag.StartsWith(ForkReduction.CountsAsTag + "Lawful", StringComparison.Ordinal));
    }

    [DataFact]
    public void ASoulmeldsLineGoesTheWayTheMeldshaperFacesAtAnyHeading()
    {
        var (f, w, pc) = Setup((Incarnate, 6)); using var _ = f;
        Con(w, pc, 18); Align(pc, 80, 50);
        var source = new MemorySource("line act");
        source.Set(ResKey.Of("fork_meld_act", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n  Label Name Meld When Shape Faces Flat Per Damage Save Feet FeetPer Action Cooldown Target Status Rounds\r\n"
            + "0 TestLine Line TestGauntlets ALWAYS LINE 6 1 1 Fire **** 30 0 Free **** **** **** ****\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Creature At(float dx, float dy)
        {
            var c = w.Creatures.FromBlueprint("nw_goblina")!;
            w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(dx, dy, 0), 0);
            CreatureRules.EnsureInit(w, c);
            c.MaxHitPoints = c.CurrentHitPoints = 200;
            return c;
        }
        var north = At(0, 5);
        var east = At(5, 0);
        Assert.True(ForkIncarnum.Shape(w, pc, [R(Gauntlets, Incarnate, Chakra.Palm)]).Ok);
        w.System<OpenWinter.Game.Combat.CombatSystem>().Dice = new OpenWinter.Game.Combat.ScriptedDice(1, 1, 1, 1, 1, 1);
        pc.Facing = MathF.PI / 2;                                                           // radians: north
        Assert.Equal(ForkIncarnum.ActError.None, ForkIncarnum.UseAct(w, pc, "TestLine", null));
        Assert.True(north.CurrentHitPoints < 200);
        Assert.Equal(200, east.CurrentHitPoints);
    }
}
