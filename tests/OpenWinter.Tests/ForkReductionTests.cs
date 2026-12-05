using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Damage reduction: what overcomes it by the book, and the classic game's powers left as they were.</summary>
public class ForkReductionTests
{
    const int Fighter = 4, Monk = 5, Paladin = 6;
    const int Longsword = 1, Longbow = 8, Arrow = 20, Warhammer = 5, Greataxe = 18, CreatureSlash = 69, CreatureHide = 73;
    const int IpEnhancement = 6, IpDamageVsGroup = 17, IpReduction = 22, IpExtraMelee = 33, IpHolyAvenger = 36, IpMaterial = 85;
    const BlowTraits None = BlowTraits.None, Magic = BlowTraits.Magic, Epic = BlowTraits.Epic, Good = BlowTraits.Good, Silver = BlowTraits.Silver,
        Cold = BlowTraits.ColdIron, Adamantine = BlowTraits.Adamantine, Slash = BlowTraits.Slashing, Pierce = BlowTraits.Piercing, Blunt = BlowTraits.Bludgeoning;

    static (World W, Area Area) Make(bool classic = false, bool leftOut = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        if (leftOut) w.PnpOffChoice = 1 << (int)PnpRule.DamageReduction;
        var area = new Area { ResRef = "reduction", Tag = "reduction" };
        w.Register(area);
        w.Areas.Add(area);
        return (w, area);
    }

    static Creature Human(World w, Area area, float x, int cls = Fighter, int level = 1, params int[] feats)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        c.Race = 6;
        c.MaxHitPoints = c.CurrentHitPoints = 100;
        c.Faction = FactionTable.Merchant;
        c.Feats.AddRange(new[] { 44, 45, 46 });
        c.Feats.AddRange(feats);
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        c.Size = 3;
        w.AddToArea(c, area, new Vector3(x, 2, 0), 0);
        return c;
    }

    static ItemProperty Ip(int type, int subType = 0, int cost = 0) => new() { Type = type, SubType = subType, CostTableValue = cost };

    static Item Give(World w, Creature c, int baseItem, int slot, params ItemProperty[] props)
    {
        var item = new Item { BaseItem = baseItem, StackSize = 1, ResRef = "r" + baseItem, Tag = "r" + baseItem, Identified = true };
        item.Properties.AddRange(props);
        w.Register(item);
        if (slot != 0) c.Equipment[slot] = item; else c.Inventory.Add(item);
        item.Possessor = c.Id;
        return item;
    }

    static Effect Reduction(World w, int amount, int power, string bypass = "")
    {
        var e = new Effect { Type = EffectConstants.Of(w).DamageReduction, DurationType = 2 };
        e.Ints[0] = amount;
        e.Ints[1] = power;
        e.Strings[ForkReduction.BypassString] = bypass;
        return e;
    }

    static BlowTraits? Traits(World w, Creature c, Creature target, Item? weapon)
    {
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        return ForkReduction.Traits(w, rules, rules.Context(c, target, weapon, false, w.System<CombatSystem>().Dice), rules.Stats(weapon));
    }

    static int Through(World w, Creature target, int power, BlowTraits? traits, int type = CombatK.DamageSlashing) =>
        HitPoints.Defend(w, target, GameObject.InvalidId, new Dictionary<int, int> { [type] = 20 }, power, false, false, null, null, false, traits).GetValueOrDefault(type);

    [Fact]
    public void AConditionIsAnyOfItsAlternativesAndAllOfEach()
    {
        var either = ReductionBypass.Parse("silver | coldiron")!;
        Assert.True(either.OvercomeBy(Silver));
        Assert.True(either.OvercomeBy(Cold | Slash));
        Assert.False(either.OvercomeBy(Magic | Adamantine));
        var both = ReductionBypass.Parse("Good+Silver")!;
        Assert.False(both.OvercomeBy(Good));
        Assert.False(both.OvercomeBy(Silver));
        Assert.True(both.OvercomeBy(Silver | Good | Slash));
        Assert.False(ReductionBypass.Parse("-")!.OvercomeBy((BlowTraits)~0));
        foreach (var bad in new[] { "", "3", "steel", "silver|", "silver+", "none", "good,evil" }) Assert.Null(ReductionBypass.Parse(bad));
    }

    [Fact]
    public void APlusBecomesMagicAndSixOrMoreEpic()
    {
        Assert.True(ForkReduction.FromPower(0).OvercomeBy(None));
        for (int power = 1; power <= 5; power++)
        {
            Assert.False(ForkReduction.FromPower(power).OvercomeBy(Slash | Adamantine));
            Assert.True(ForkReduction.FromPower(power).OvercomeBy(Magic));
        }
        for (int power = 6; power <= 21; power++)
        {
            Assert.False(ForkReduction.FromPower(power).OvercomeBy(Magic));
            Assert.True(ForkReduction.FromPower(power).OvercomeBy(Magic | Epic));
        }
    }

    [DataFact]
    public void TheClassicGameStillComparesPowersOnly() => PowersOnly(classic: true);

    /// <summary>The tabletop rules with damage reduction left out (PnpRule.DamageReduction) play it as the classic game does.</summary>
    [DataFact]
    public void LeftOutOfTheTabletopRulesItComparesPowersOnly()
    {
        PowersOnly(classic: false);
        var (w, area) = Make(leftOut: true);
        Assert.False(w.Pnp(PnpRule.DamageReduction));
        Assert.True(w.Pnp(PnpRule.Tumble));
        Assert.Equal(1 << 25, w.Module.Locals.Ints[World.PnpOffVariable]);
        // A spell's reduction isn't given the book's condition, and the classes' own add up as in the classic game.
        var t = Human(w, area, 6);
        var stoneskin = Reduction(w, 10, 5, "");
        stoneskin.SpellId = 172;
        ForkReduction.Stamp(w, stoneskin);
        Assert.Equal("", stoneskin.Strings[ForkReduction.BypassString]);
        w.PnpOffChoice = 0;
        Assert.True(w.Pnp(PnpRule.DamageReduction));
        ForkReduction.Stamp(w, stoneskin);
        Assert.Equal("adamantine", stoneskin.Strings[ForkReduction.BypassString]);
        t.Effects.Add(stoneskin);
        Assert.Equal(10, Through(w, t, 5, Magic | Epic));                       // by the book only adamantine gets through
        w.PnpOffChoice = 1 << (int)PnpRule.DamageReduction;
        Assert.Equal(20, Through(w, t, 5, Magic | Epic));                       // left out again: a +5 weapon does
        Assert.Equal(10, Through(w, t, 4, Adamantine));
    }

    static void PowersOnly(bool classic)
    {
        var (w, area) = Make(classic, leftOut: !classic);
        var t = Human(w, area, 6);
        var e = Reduction(w, 5, 0, "silver");                                   // the condition means nothing here
        t.Effects.Add(e);
        for (int wanted = 0; wanted <= 21; wanted++)
        {
            e.Ints[1] = wanted;
            for (int power = 0; power <= 21; power++)
            {
                Assert.Equal(power < wanted ? 15 : 20, Through(w, t, power, null));
                Assert.Equal(power < wanted ? 15 : 20, Through(w, t, power, (BlowTraits)~0));
            }
        }
        t.Effects.Clear();
        var property = Ip(IpReduction, cost: 1);
        Give(w, t, CreatureHide, EquipSlot.CreatureArmour, property);
        for (int row = 0; row < 20; row++)
        {
            property.SubType = row;
            for (int power = 0; power <= 21; power++)
                Assert.Equal(power < ItemPropertyRules.ProtectionPower(row) ? 5 : 0, ItemPropertyRules.ItemDamageReduction(w, t, power));
        }
        var c = Human(w, area, 2);
        Assert.Null(Traits(w, c, t, Give(w, c, Longsword, EquipSlot.RightHand, Ip(IpEnhancement, cost: 3))));
    }

    [DataFact]
    public void ASpellsDamageIgnoresReductionByTheBookOnly()
    {
        foreach (var (classic, leftOut) in new[] { (false, false), (true, false), (false, true) })
        {
            var (w, area) = Make(classic, leftOut);
            var t = Human(w, area, 6);
            t.Effects.Add(Reduction(w, 5, 1, "-"));
            Assert.Equal(15, Through(w, t, 0, None));
            Assert.Equal(classic || leftOut ? 15 : 20, Through(w, t, 0, BlowTraits.Spell));
        }
    }

    [DataFact]
    public void TheTableSaysWhatTheBookDoesForSpellsAndHides()
    {
        const int Stoneskin = 172, IronGolem = 89, Mummy = 58, Permanent = 2;
        foreach (var classic in new[] { false, true })
        {
            var (w, area) = Make(classic);
            var source = new MemorySource("fork reduction");
            source.Set(ResKey.Of(ForkReduction.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
                "2DA V2.0\r\n\r\n   Kind Id Amount Bypass\r\n0 spell 172 **** adamantine\r\n1 appearance 89 15 adamantine\r\n2 appearance 58 **** -\r\n3 spell 1 **** steel\r\n4 race 226 10 coldiron\r\n5 feat 2 2 adamantine\r\n"));
            w.Resources.AddFirst(source);
            w.Resources.ClearCaches();
            var t = Human(w, area, 6);

            // A spell's reduction says "+5"; by the book adamantine overcomes it and a magic weapon doesn't.
            var e = Reduction(w, 10, 5);
            e.SpellId = Stoneskin;
            w.System<EffectSystem>().Apply(e, Permanent, t, 0);
            Assert.Equal(10, Through(w, t, 1, Magic | Slash));
            Assert.Equal(classic ? 10 : 20, Through(w, t, 1, Adamantine | Slash));
            Assert.Equal(classic ? 20 : 10, Through(w, t, 5, Magic | Slash));
            t.Effects.Clear();
            // What the effect says itself stays, as does a spell the table doesn't know or says nonsense of.
            foreach (var (spell, own) in new[] { (Stoneskin, "silver"), (2, ""), (1, "") })
            {
                e = Reduction(w, 10, 5, own);
                e.SpellId = spell;
                w.System<EffectSystem>().Apply(e, Permanent, t, 0);
                Assert.Equal(own, t.Effects.Single(x => x.Type == e.Type).Strings[ForkReduction.BypassString]);
                t.Effects.Clear();
            }

            // A monster's hide: 30/+3 in the game's data, 15/adamantine by the book.
            Give(w, t, CreatureHide, EquipSlot.CreatureArmour, Ip(IpReduction, subType: 2, cost: 6));
            t.AppearanceType = IronGolem;
            int Soak(BlowTraits traits, int power) => ItemPropertyRules.ItemDamageReduction(w, t, ForkReduction.Blow(w, power, traits, 0));
            Assert.Equal(classic ? 30 : 15, Soak(Magic | Slash, 2));
            Assert.Equal(classic ? 30 : 0, Soak(Adamantine, 2));
            Assert.Equal(classic ? 0 : 15, Soak(Magic | Epic, 3));
            t.AppearanceType = Mummy;                                           // nothing overcomes it; the game's amount stays
            Assert.Equal(30, Soak((BlowTraits)~0 & ~BlowTraits.Spell, 2));
            t.AppearanceType = 6;                                               // not in the table: the power says
            Assert.Equal(classic ? 30 : 0, Soak(Magic, 2));
            // The reduction of a ring isn't the monster's own.
            t.AppearanceType = IronGolem;
            t.Equipment.Remove(EquipSlot.CreatureArmour);
            Give(w, t, 52, EquipSlot.LeftRing, Ip(IpReduction, subType: 2, cost: 6));
            Assert.Equal(classic ? 30 : 0, Soak(Magic, 2));

            // What a race has by birth is on the character's skin as 10/+1; by the book cold iron overcomes a pixie's.
            // Another reduction on the same skin (a class's) isn't the race's, and what it looks like comes first.
            t.Equipment.Remove(EquipSlot.LeftRing);
            t.AppearanceType = 6;
            t.Race = 226;
            Give(w, t, CreatureHide, EquipSlot.CreatureArmour, Ip(IpReduction, subType: 0, cost: 2));
            Assert.Equal(classic ? 0 : 10, Soak(Magic, 1));
            Assert.Equal(classic ? 10 : 0, Soak(BlowTraits.ColdIron, 0));
            t.Equipment[EquipSlot.CreatureArmour].Properties.Add(Ip(IpReduction, subType: 2, cost: 3));
            Assert.Equal(classic ? 15 : 10, Soak(Magic, 1));
            Assert.Equal(15, Soak(BlowTraits.ColdIron, 0));
            t.AppearanceType = IronGolem;
            Assert.Equal(classic ? 15 : 0, Soak(Adamantine, 0));
            // The race has it by the book even when the game's data put nothing on the skin (the kyton).
            t.Equipment.Remove(EquipSlot.CreatureArmour);
            t.AppearanceType = 6;
            Assert.Equal(classic ? 0 : 10, Soak(Magic, 1));
            Assert.Equal(0, Soak(BlowTraits.ColdIron, 0));
            t.Race = 6;

            // A feat that gives a reduction of itself (the warforged's Adamantine Body: 2/adamantine), by the book only.
            t.Equipment.Remove(EquipSlot.CreatureArmour);
            t.AppearanceType = 6;
            Assert.Equal(0, Soak(Magic, 1));
            t.Feats.Add(2);
            Assert.Equal(classic ? 0 : 2, Soak(Magic, 1));
            Assert.Equal(0, Soak(Adamantine, 0));
            t.Feats.Remove(2);
        }
    }

    [Fact]
    public void EveryLineOfTheEnginesOwnTableSaysSomething()
    {
        var t = OpenWinter.Aurora.Formats.TwoDA.Parse(System.Text.Encoding.ASCII.GetBytes(ForkReduction.BuiltInText));
        var seen = new HashSet<(string, int)>();
        Assert.True(t.RowCount > 60);
        for (int i = 0; i < t.RowCount; i++)
        {
            Assert.Contains(t.Get(i, "Kind"), new[] { "spell", "appearance", "race", "feat" });
            Assert.NotNull(ReductionBypass.Parse(t.Get(i, "Bypass")));
            Assert.NotEqual("", t.Get(i, "Check"));
            Assert.True(seen.Add((t.Get(i, "Kind"), t.GetInt(i, "Id", -1))), $"line {i} twice");
        }
    }

    [DataFact]
    public void WithoutTheFileTheEnginesOwnTableIsUsedWhereTheNamesAgree()
    {
        const int Stoneskin = 172, GreaterStoneskin = 74, IronGolem = 89, Permanent = 2;
        var (w, area) = Make();
        var t = Human(w, area, 6);
        var e = Reduction(w, 10, 5);
        e.SpellId = Stoneskin;
        w.System<EffectSystem>().Apply(e, Permanent, t, 0);
        Assert.Equal("adamantine", t.Effects.Single(x => x.Type == e.Type).Strings[ForkReduction.BypassString]);
        t.Effects.Clear();
        e = Reduction(w, 20, 5);
        e.SpellId = GreaterStoneskin;                                           // no entry in the book: ruled like stoneskin
        w.System<EffectSystem>().Apply(e, Permanent, t, 0);
        Assert.Equal("adamantine", t.Effects.Single(x => x.Type == e.Type).Strings[ForkReduction.BypassString]);
        t.Effects.Clear();

        Give(w, t, CreatureHide, EquipSlot.CreatureArmour, Ip(IpReduction, subType: 2, cost: 6));
        t.AppearanceType = IronGolem;
        Assert.Equal(0, ItemPropertyRules.ItemDamageReduction(w, t, ForkReduction.Blow(w, 0, Adamantine, 0)));
        Assert.Equal(30, ItemPropertyRules.ItemDamageReduction(w, t, ForkReduction.Blow(w, 5, Magic, 0)));

        // Another set of haks has something else in that row: the line doesn't count.
        var source = new MemorySource("other appearances");
        source.Set(ResKey.Of("appearance", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   LABEL\r\n" + string.Concat(Enumerable.Range(0, 90).Select(i => i + " Cow\r\n"))));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(0, ItemPropertyRules.ItemDamageReduction(w, t, ForkReduction.Blow(w, 5, Magic, 0)));
    }

    [DataFact]
    public void ClassesAndFeatsGiveTheirOwn()
    {
        const int Barbarian = 0, Monk = 5, Defender = 36, Barbarian1 = 196, PerfectSelf = 216, Epic3 = 492, DefenderFeat = 948;
        int Soak(World w, Creature c, BlowTraits traits, int power = 0) => ItemPropertyRules.ItemDamageReduction(w, c, ForkReduction.Blow(w, power, traits, 0));
        var (w, area) = Make();
        // By the book the level decides: 1/- at 7th, 2/- at 10th, 5/- at 19th; nothing overcomes it but a spell.
        Assert.Equal(0, Soak(w, Human(w, area, 1, Barbarian, 6), None));
        Assert.Equal(1, Soak(w, Human(w, area, 2, Barbarian, 7), Magic | Epic | Adamantine));
        Assert.Equal(5, Soak(w, Human(w, area, 3, Barbarian, 19), None));
        Assert.Equal(0, Soak(w, Human(w, area, 4, Barbarian, 19), BlowTraits.Spell));
        Assert.Equal(3, Soak(w, Human(w, area, 5, Defender, 6), None));
        Assert.Equal(6, Soak(w, Human(w, area, 6, Defender, 10), None));
        // The epic feat adds to the class's; two classes don't add to each other.
        var both = Human(w, area, 7, Barbarian, 10, Epic3);
        both.Classes.Add(new CreatureClass { Class = Defender, Level = 6 });
        Assert.Equal(6, Soak(w, both, None));
        // Perfect Self: 10/magic.
        var monk = Human(w, area, 8, Monk, 20, PerfectSelf);
        Assert.Equal(10, Soak(w, monk, None));
        Assert.Equal(0, Soak(w, monk, Magic));

        // The classic game: the feats decide, they add up, and Perfect Self is 20/+1.
        var (old, oldArea) = Make(classic: true);
        Assert.Equal(0, Soak(old, Human(old, oldArea, 1, Barbarian, 7), None));
        Assert.Equal(1, Soak(old, Human(old, oldArea, 2, Barbarian, 11, Barbarian1), None, 5));
        var sum = Human(old, oldArea, 3, Barbarian, 11, Barbarian1, DefenderFeat, Epic3);
        sum.Classes.Add(new CreatureClass { Class = Defender, Level = 6 });
        Assert.Equal(7, Soak(old, sum, None));
        var oldMonk = Human(old, oldArea, 4, Monk, 20, PerfectSelf);
        Assert.Equal(20, Soak(old, oldMonk, None));
        Assert.Equal(0, Soak(old, oldMonk, None, 1));
    }

    [DataFact]
    public void ByTheBookTheTraitsDecide()
    {
        var (w, area) = Make();
        var t = Human(w, area, 6);
        var e = Reduction(w, 5, 3);
        t.Effects.Add(e);
        Assert.Equal(15, Through(w, t, 0, Slash));
        Assert.Equal(20, Through(w, t, 0, Slash | Magic));                      // +3 is just magic
        Assert.Equal(20, Through(w, t, 1, null));                               // a script's power alone
        Assert.Equal(15, Through(w, t, 0, null));
        e.Strings[ForkReduction.BypassString] = "bludgeoning";
        Assert.Equal(15, Through(w, t, 20, null));                              // no power makes a cut a blow
        Assert.Equal(20, Through(w, t, 0, null, CombatK.DamageBludgeoning));
        e.Strings[ForkReduction.BypassString] = "-";
        Assert.Equal(15, Through(w, t, 20, (BlowTraits)~0 & ~BlowTraits.Spell));      // all but a spell
        Assert.Equal(20, Through(w, t, 0, null, CombatK.DamageFire));           // energy isn't reduced
        e.Strings[ForkReduction.BypassString] = "no such thing";
        Assert.Equal(20, Through(w, t, 0, Slash | Magic));                      // falls back to the power
        var better = Reduction(w, 8, 1, "adamantine");                          // the best that applies, no stacking
        t.Effects.Add(better);
        Assert.Equal(12, Through(w, t, 0, Slash | Magic));
    }

    static (NwnxValue Back, int Result) Bypass(World w, NwnxValue reduction, string text)
    {
        var registry = w.System<NwnxRegistry>();
        registry.Stack.Push(NwnxValue.String(text));
        registry.Stack.Push(reduction);
        Assert.True(registry.Call("NWNX_OpenWinter", "ReductionBypass"));
        int result = (int)registry.PopAs(NwnxType.Int)!;
        return (registry.Stack.Pop()!.Value, result);
    }

    [DataFact]
    public void AScriptSaysWhatOvercomesAReductionEffect()
    {
        var (w, area) = Make();
        var t = Human(w, area, 6);
        var made = Reduction(w, 5, 1);
        var visual = new Effect { Type = EffectConstants.Of(w)["EFFECT_TYPE_VISUALEFFECT"], DurationType = 2 };
        var link = new Effect { Type = made.Type, DurationType = 2 };
        link.Linked.Add(made);
        link.Linked.Add(visual);

        var (back, result) = Bypass(w, new NwnxValue(NwnxType.Effect, link), "evil");
        Assert.Equal(1, result);
        var written = Assert.IsType<Effect>(back.Value);
        Assert.Equal("", made.Strings[ForkReduction.BypassString]);             // a copy: the script's own effect is as it was
        Assert.Equal("evil", written.Leaves.Single(l => l.Type == made.Type).Strings[ForkReduction.BypassString]);
        Assert.Equal("", written.Leaves.Single(l => l.Type == visual.Type).Strings[ForkReduction.BypassString]);
        w.System<EffectSystem>().Apply(written, 2, t, 0);
        Assert.Equal(15, Through(w, t, 5, Slash | Magic));                      // +5 doesn't overcome 5/evil
        Assert.Equal(20, Through(w, t, 0, Slash | BlowTraits.Evil));

        Assert.Equal(1, Bypass(w, new NwnxValue(NwnxType.Effect, Reduction(w, 5, 1)), "coldiron|good+silver").Result);
        Assert.Equal(1, Bypass(w, new NwnxValue(NwnxType.Effect, Reduction(w, 5, 1)), "-").Result);
        var cleared = Bypass(w, new NwnxValue(NwnxType.Effect, Reduction(w, 5, 1, "good")), "");
        Assert.Equal(1, cleared.Result);
        Assert.True(ForkReduction.Of((Effect)cleared.Back.Value!).OvercomeBy(Magic));    // back to its power

        var unread = Reduction(w, 5, 1);
        var bad = Bypass(w, new NwnxValue(NwnxType.Effect, unread), "good+mithral");
        Assert.Equal(ForkReduction.BypassUnreadable, bad.Result);
        Assert.Same(unread, bad.Back.Value);
        var notOne = Bypass(w, new NwnxValue(NwnxType.Effect, visual), "evil");
        Assert.Equal(ForkReduction.BypassNotReduction, notOne.Result);
        Assert.Same(visual, notOne.Back.Value);
        Assert.Equal(ForkReduction.BypassNotReduction, Bypass(w, NwnxValue.Int(3), "evil").Result);
    }

    [DataFact]
    public void AScriptSaysWhatOvercomesAReductionPropertyAndItIsSaved()
    {
        var (w, area) = Make();
        var t = Human(w, area, 6);
        var made = Ip(IpReduction, subType: 4, cost: 1);                         // 5 soak against +5
        var (back, result) = Bypass(w, new NwnxValue(NwnxType.ItemProperty, made), "silver");
        Assert.Equal(1, result);
        var written = Assert.IsType<ItemProperty>(back.Value);
        Assert.Equal("", made.Bypass);
        Assert.NotEqual(made.Id, written.Id);
        var skin = Give(w, t, CreatureHide, EquipSlot.CreatureArmour, written);
        int Soak(BlowTraits traits, int power) => ItemPropertyRules.ItemDamageReduction(w, t, ForkReduction.Blow(w, power, traits, 0));
        Assert.Equal(5, Soak(Slash | Magic | Epic, 20));
        Assert.Equal(0, Soak(Slash | Silver, 0));

        var copy = w.Items.FromTemplate(ObjectSerializer.Serialize(w, skin)!);
        Assert.Equal("silver", copy.Properties.Single().Bypass);
        written.Bypass = "";
        Assert.Equal("", w.Items.FromTemplate(ObjectSerializer.Serialize(w, skin)!).Properties.Single().Bypass);

        Assert.Equal(ForkReduction.BypassUnreadable, Bypass(w, new NwnxValue(NwnxType.ItemProperty, made), "silver,good").Result);
        Assert.Equal(ForkReduction.BypassNotReduction, Bypass(w, new NwnxValue(NwnxType.ItemProperty, Ip(IpEnhancement, cost: 1)), "silver").Result);
    }

    [DataFact]
    public void AWrittenConditionIsIgnoredInTheClassicGame()
    {
        var (w, area) = Make(classic: true);
        var t = Human(w, area, 6);
        var (back, result) = Bypass(w, new NwnxValue(NwnxType.Effect, Reduction(w, 5, 1)), "adamantine");
        Assert.Equal(1, result);
        t.Effects.Add((Effect)back.Value!);
        Assert.Equal(20, Through(w, t, 1, null));                               // +1 still overcomes it
        Assert.Equal(15, Through(w, t, 0, Adamantine));
        var (prop, _) = Bypass(w, new NwnxValue(NwnxType.ItemProperty, Ip(IpReduction, subType: 0, cost: 1)), "adamantine");
        t.Effects.Clear();
        Give(w, t, CreatureHide, EquipSlot.CreatureArmour, (ItemProperty)prop.Value!);
        Assert.Equal(0, ItemPropertyRules.ItemDamageReduction(w, t, 1));
        Assert.Equal(5, ItemPropertyRules.ItemDamageReduction(w, t, 0));
    }

    [DataFact]
    public void AConditionOutlivesASave()
    {
        var (w, _) = Make();
        var read = NativeEffects.Read(w, NativeEffects.Write(w, Reduction(w, 10, 5, "good+silver")), out _);
        Assert.Equal("good+silver", read!.Strings[ForkReduction.BypassString]);
        Assert.False(ForkReduction.Of(read).OvercomeBy(Silver | Magic));
        Assert.True(ForkReduction.Of(read).OvercomeBy(Silver | Good));
        var old = NativeEffects.Read(w, NativeEffects.Write(w, Reduction(w, 10, 5)), out _);
        Assert.Equal(5, old!.Ints[1]);
        Assert.True(ForkReduction.Of(old).OvercomeBy(Magic));
    }

    [DataFact]
    public void AWeaponIsWhatItIsMadeOfAndHowItIsEnchanted()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var t = Human(w, area, 6);
        BlowTraits? Of(int baseItem, params ItemProperty[] props) => Traits(w, c, t, Give(w, c, baseItem, EquipSlot.RightHand, props));
        Assert.Equal(Slash, Of(Longsword));
        Assert.Equal(Blunt, Of(Warhammer));
        Assert.Equal(Slash | Magic, Of(Longsword, Ip(IpEnhancement, cost: 1)));
        Assert.Equal(Slash | Magic, Of(Longsword, Ip(IpEnhancement, cost: 5)));
        Assert.Equal(Slash | Magic | Epic, Of(Longsword, Ip(IpEnhancement, cost: 6)));
        Assert.Equal(Slash | Pierce, Of(Longsword, Ip(IpExtraMelee, 1)));
        Assert.Equal(Slash | Adamantine, Of(Longsword, Ip(IpMaterial, cost: 1)));
        Assert.Equal(Slash | Cold, Of(Longsword, Ip(IpMaterial, cost: 5)));
        Assert.Equal(Slash | Silver, Of(Longsword, Ip(IpMaterial, cost: 13)));
        Assert.Equal(Slash | Silver, Of(Longsword, Ip(IpMaterial, cost: 14)));
        Assert.Equal(Slash, Of(Longsword, Ip(IpMaterial, cost: 11)));           // mithral is no silver
        Assert.Equal(Slash | BlowTraits.Chaotic, Of(Longsword, Ip(IpDamageVsGroup, 2, 1)));
        Assert.Equal(Slash | BlowTraits.Lawful, Of(Longsword, Ip(IpDamageVsGroup, 3, 1)));
        Assert.Equal(Slash | BlowTraits.Evil, Of(Longsword, Ip(IpDamageVsGroup, 4, 1)));
        Assert.Equal(Slash | Good, Of(Longsword, Ip(IpDamageVsGroup, 5, 1)));
        Assert.Equal(Slash, Of(Longsword, Ip(IpDamageVsGroup, 1, 1)));          // against neutrals: no side
        Assert.Equal(Slash, Of(Longsword, Ip(IpHolyAvenger)));
        var paladin = Human(w, area, 4, Paladin, 5);
        Assert.Equal(Slash | Good, Traits(w, paladin, t, Give(w, paladin, Longsword, EquipSlot.RightHand, Ip(IpHolyAvenger))));
    }

    [DataFact]
    public void AnArrowHasItsBowsMagicAndAlignmentButItsOwnMaterial()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var t = Human(w, area, 6);
        var bow = Give(w, c, Longbow, EquipSlot.RightHand, Ip(IpEnhancement, cost: 2), Ip(IpDamageVsGroup, 5, 1), Ip(IpMaterial, cost: 1));
        var arrow = Give(w, c, Arrow, EquipSlot.Arrows, Ip(IpMaterial, cost: 5));
        Assert.Equal(Pierce | Magic | Good | Cold, Traits(w, c, t, bow));
        bow.Properties.Clear();
        Assert.Equal(Pierce | Cold, Traits(w, c, t, bow));
        arrow.Properties.Add(Ip(IpEnhancement, cost: 1));
        Assert.Equal(Pierce | Cold | Magic, Traits(w, c, t, bow));
    }

    [DataFact]
    public void AMonksFistsAreMagicThenLawfulThenAdamantine()
    {
        var (w, area) = Make();
        var t = Human(w, area, 9);
        BlowTraits? Fists(int level, params int[] feats) => Traits(w, Human(w, area, 2, Monk, level, feats), t, null);
        Assert.Equal(Blunt, Fists(3));
        Assert.Equal(Blunt | Magic, Fists(4));
        Assert.Equal(Blunt | Magic, Fists(9));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful, Fists(10));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful, Fists(15));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful | Adamantine, Fists(16));
        Assert.Equal(Blunt | Magic | BlowTraits.Lawful | Adamantine | Epic, Fists(21, CombatK.FeatEpicKiStrike4));
        Assert.Equal(Blunt | Magic, Traits(w, Human(w, area, 4, Fighter, 1, CombatK.FeatKiStrike), t, null));
        var armed = Human(w, area, 5, Monk, 16);
        Assert.Equal(Slash, Traits(w, armed, t, Give(w, armed, Longsword, EquipSlot.RightHand)));   // only her fists
    }

    [DataFact]
    public void NaturalWeaponsShareTheirOwnersOwnReduction()
    {
        var (w, area) = Make();
        var t = Human(w, area, 9);
        var c = Human(w, area, 2);
        var claw = Give(w, c, CreatureSlash, EquipSlot.CreatureRight);
        Assert.Equal(None, Traits(w, c, t, claw) & (Magic | Epic));
        c.Effects.Add(Reduction(w, 10, 5));                                     // a spell doesn't make them magic
        Assert.Equal(None, Traits(w, c, t, claw) & (Magic | Epic));
        var property = Ip(IpReduction, 2, 1);
        Give(w, c, CreatureHide, EquipSlot.CreatureArmour, property);
        Assert.Equal(Magic, Traits(w, c, t, claw) & (Magic | Epic));
        property.SubType = 5;                                                   // +6
        Assert.Equal(Magic | Epic, Traits(w, c, t, claw) & (Magic | Epic));
        Assert.Equal(Slash, Traits(w, c, t, Give(w, c, Longsword, EquipSlot.RightHand)));           // not a held weapon
    }

    [DataFact]
    public void TheWeaponPickedAndTheWeaponThatWorksFollowTheSameRule()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var silver = Give(w, c, Longsword, 0, Ip(IpMaterial, cost: 14));
        var axe = Give(w, c, Greataxe, 0, Ip(IpEnhancement, cost: 1));
        var t = Human(w, area, 6);
        t.Effects.Add(Reduction(w, 10, 1, "silver"));
        Assert.Equal(silver, Assert.Single(MostDamagingWeapon.Melee(w, c, t, false)).Item);
        Assert.True(ForkReduction.WeaponEffective(w, c, silver, t, false));
        Assert.False(ForkReduction.WeaponEffective(w, c, axe, t, false));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(axe, Assert.Single(MostDamagingWeapon.Melee(w, c, t, false)).Item);
    }

    [DataFact]
    public void AHitInCombatCarriesItsTraitsToTheTarget()
    {
        var (w, area) = Make();
        var combat = w.System<CombatSystem>();
        var c = Human(w, area, 2);
        var t = Human(w, area, 3);
        var sword = Give(w, c, Longsword, EquipSlot.RightHand, Ip(IpMaterial, cost: 5));
        var e = Reduction(w, 50, 1, "coldiron");
        t.Effects.Add(e);
        int Dealt()
        {
            combat.Dice = new ScriptedDice(7, 15, 6);
            return combat.Resolve(combat.Rules is CreatureCombatRules r ? r.Context(c, t, sword, false, combat.Dice) : null!).Dealt;
        }
        Assert.True(Dealt() > 0);
        e.Strings[ForkReduction.BypassString] = "silver";
        Assert.Equal(0, Dealt());
    }

    /// <summary>Request 393 (E53): "aerial creatures deal 1 less damage to you": a feat's reduction that a grounded attacker's blow overcomes.</summary>
    [DataFact]
    public void AReductionThatOnlyAFlierMeetsIsOvercomeByEveryGroundedAttacker()
    {
        var (w, area) = Make();
        var source = new MemorySource("fork reduction");
        source.Set(ResKey.Of(ForkReduction.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Kind Id Amount Bypass\r\n0 feat 2 1 grounded\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var holder = Human(w, area, 6, Fighter, 1, 2);
        var attacker = Human(w, area, 8);
        var sword = Give(w, attacker, Longsword, EquipSlot.RightHand);
        int Soak() => ItemPropertyRules.ItemDamageReduction(w, holder, ForkReduction.Blow(w, 0, Traits(w, attacker, holder, sword), 0));
        Assert.Equal(0, Soak());                                            // on the ground: it gets through
        attacker.Locals.Ints[CreatureRules.FlyLocal] = 10;
        Assert.Equal(1, Soak());                                            // in the air: 1 less
        attacker.Locals.Ints.Remove(CreatureRules.FlyLocal);
    }

    /// <summary>Request 423: OW_Grant "Penetration|Element:Fire" makes the creature's weapons count as fire against a reduction fire overcomes.</summary>
    [DataFact]
    public void AGrantedElementOvercomesTheReductionOfThatElementOnly()
    {
        var (w, area) = Make();
        var c = Human(w, area, 2);
        var sword = Give(w, c, Longsword, 0);
        var t = Human(w, area, 6);
        t.Effects.Add(Reduction(w, 10, 1, "fire"));
        Assert.True(ReductionBypass.Parse("fire|water")!.OvercomeBy(BlowTraits.Water));
        Assert.False(ForkReduction.WeaponEffective(w, c, sword, t, false));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "aura/fire", "Penetration|Element:fire", "untyped", 1, "Session"));
        Assert.Equal(BlowTraits.Fire, ForkBonuses.GrantedElements(w, c));
        Assert.Equal(0, ForkBonuses.ToPenetration(w, c, t));
        Assert.True(ForkReduction.WeaponEffective(w, c, sword, t, false));
        t.Effects.Clear();
        t.Effects.Add(Reduction(w, 10, 1, "water"));
        Assert.False(ForkReduction.WeaponEffective(w, c, sword, t, false));
        Assert.NotEqual(ForkBonuses.Result.Done, ForkBonuses.Grant(w, c, "aura/x", "Penetration|Element:Wood", "untyped", 1, "Session"));
        Assert.True(ForkBonuses.Revoke(w, c, "aura/fire"));
        t.Effects.Clear();
        t.Effects.Add(Reduction(w, 10, 1, "fire"));
        Assert.False(ForkReduction.WeaponEffective(w, c, sword, t, false));
    }
}
