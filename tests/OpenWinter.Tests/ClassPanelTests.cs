using System.Numerics;
using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The class panel: each class's rows say what its local variables say, and the two rule sets show what they have.</summary>
public class ClassPanelTests
{
    const int MaximizeFeat = 25, Maximize = 4, SuddenMaximize = 27441, SuddenEmpower = 27440;

    static PanelRow Row(PanelGroup g, string label) => g.Rows.First(r => r.Label == label);
    static bool HasRow(PanelGroup g, string label) => g.Rows.Any(r => r.Label == label);

    [DataFact]
    public void ACharacterWithNoneOfTheClassesHasNoPanel()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Plain");
        Assert.All(ClassPanels.Describe(f.Server.World, session.Creature!), g => Assert.StartsWith(ClassPanels.GenericPrefix, g.Id));   // only a plain class page
    }

    [DataFact]
    public void TheDragonkithPanelFollowsTheBondTheDragonAndItsRegard()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Kith"); var (b, _) = f.Join("Wyrm");
        var w = f.Server.World; var pc = a.Creature!; var dragon = b.Creature!;
        pc.Feats.Add(ClassPanels.FeatDragonMetallic); pc.Feats.Add(ForkCompanion.FeatShareSpells);

        var g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal("No dragon chosen yet", Row(g, "Bond").Value);
        Assert.Equal("Choose your dragon", g.Rows.Last(r => r.Kind == PanelRowKind.Action).Label);

        pc.Locals.Ints[ForkCompanion.ColorLocal] = 4;                                   // silver
        pc.Locals.Ints[ForkCompanion.TrialLocal] = 1;
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal("On trial", Row(g, "Bond").Value);
        Assert.Equal("Silver dragon", Row(g, "Dragon").Value);
        Assert.Equal("At its lair", Row(g, "Whereabouts").Value);
        Assert.False(HasRow(g, "Regard"));                                              // nothing to think of a stranger yet

        pc.Locals.Ints.Remove(ForkCompanion.TrialLocal);
        pc.Locals.Objects[ForkCompanion.DragonLocal] = dragon.Id;
        dragon.Position = pc.Position + new Vector3(1, 0, 0);
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal("Bonded", Row(g, "Bond").Value);
        Assert.Equal("Beside you", Row(g, "Whereabouts").Value);
        Assert.Equal("Friendly", Row(g, "Regard").Value);                               // 50 until something moves it
        Assert.True(Row(g, "Share spells").On);
        Assert.Equal("In effect", Row(g, "Share spells").Value);
        Assert.Equal(dragon.MaxHitPoints, Row(g, "Hit points").Max);

        dragon.Position = pc.Position + new Vector3(10, 0, 0);
        Assert.Equal("Too far apart (within 5 feet)", Row(ClassPanels.Dragonkith(w, pc)!, "Share spells").Value);
        pc.Locals.Ints["ZH_DK_MOOD"] = 21;                                              // regard 20: cold
        pc.Locals.Ints[ForkCompanion.ColdLocal] = 1;
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal("Cold (no shared spells, no blessing)", Row(g, "Regard").Value);
        Assert.Equal("The dragon is cold toward you", Row(g, "Share spells").Value);
        pc.Locals.Ints["ZH_DK_WARN"] = 3;
        var regard = Row(ClassPanels.Dragonkith(w, pc)!, "Regard");
        Assert.Equal(("About to leave you ({0} rests left)", "2", PanelSeverity.Bad), (regard.Value, regard.Args[0], regard.Severity));

        dragon.Locals.Floats[ForkCompanion.RechargeLocal] = (float)w.Time + 12;
        pc.Locals.Ints["ZH_DK_TASK"] = 2; pc.Locals.Ints["ZH_DK_EVENT"] = 1; pc.Locals.Ints["OW_UNTIL_REST_DKCHAT"] = 1;
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal(PanelRowKind.Timer, Row(g, "Breath weapon ready in").Kind);
        Assert.Equal("Bring it a potion", Row(g, "Errand").Value);
        Assert.Equal("Intruders at the lair!", Row(g, "Lair").Value);
        Assert.Equal(["Talk with the dragon"], Row(g, "Done today (again after a rest)").Items);

        // The bond broken: the scripts take the feats away, and the panel still says what happened.
        pc.Feats.Remove(ClassPanels.FeatDragonMetallic); pc.Locals.Ints["ZH_DK_LOST"] = 1;
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal("Broken", Row(g, "Bond").Value);
        Assert.DoesNotContain(g.Rows, r => r.Kind == PanelRowKind.Action);
    }

    [DataFact]
    public void UnderClassicRulesTheDragonIsOnlyCalledAndSentAway()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Kith"); var (b, _) = f.Join("Wyrm");
        var w = f.Server.World; var pc = a.Creature!; var dragon = b.Creature!;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Feats.Add(ClassPanels.FeatDragonChromatic); pc.Feats.Add(ForkCompanion.FeatShareSpells);
        var g = ClassPanels.Dragonkith(w, pc)!;
        Assert.False(HasRow(g, "Bond"));
        Assert.Equal("Not with you", Row(g, "Whereabouts").Value);
        Assert.Equal("Call the dragon", g.Rows.Last().Label);

        pc.Locals.Objects[ForkCompanion.DragonLocal] = dragon.Id;
        dragon.Position = pc.Position + new Vector3(10, 0, 0);
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.False(HasRow(g, "Regard"));
        Assert.Equal("Your spells also reach the dragon", Row(g, "Share spells").Value);  // no touch range, no switch
        Assert.Equal(-1, Row(g, "Share spells").Feat);
        Assert.Equal("Send the dragon away", g.Rows.Last().Label);

        pc.Locals.Objects.Remove(ForkCompanion.DragonLocal); pc.Locals.Ints["OW_UNTIL_REST_DK"] = 1;
        g = ClassPanels.Dragonkith(w, pc)!;
        Assert.Equal("Dead; rest before you call another", Row(g, "Whereabouts").Value);
        Assert.Equal("Rest first.", g.Rows.Last().Disabled);
    }

    [DataFact]
    public void TheIncantatrixPanelShowsWhatWaitsAndWhatEachAbilityMayTake()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Incant"); var (b, _) = f.Join("Friend");
        var w = f.Server.World; var pc = a.Creature!; var friend = b.Creature!;
        pc.Feats.AddRange([MaximizeFeat, ForkIncantatrix.FeatInstant1, ForkIncantatrix.FeatMetamagicEffect, ForkIncantatrix.FeatSnatchSpell]);
        friend.Feats.Add(MaximizeFeat);

        var g = ClassPanels.Incantatrix(w, pc)!;
        Assert.Single(Row(g, "Instant metamagic").Items);                               // Maximize Spell
        Assert.Equal("You have no metamagic feat it can use.", Row(g, "Metamagic effect").Disabled);   // only Extend or Persistent
        Assert.Equal("", Row(g, "Snatch spell").Disabled);                               // needs no metamagic
        Assert.False(HasRow(g, "On your next spell"));

        pc.Locals.Ints[ForkIncantatrix.InstantLocal] = Maximize;
        pc.Locals.Ints[ForkIncantatrix.CoopMetaLocal] = Maximize;
        pc.Locals.Objects[ForkIncantatrix.CoopByLocal] = friend.Id;
        pc.Locals.Floats[ForkIncantatrix.CoopUntilLocal] = (float)w.Time + 6;
        g = ClassPanels.Incantatrix(w, pc)!;
        Assert.Equal(Row(g, "Instant metamagic").Items[0], Row(g, "On your next spell").Args[0]);
        Assert.Equal(PanelRowKind.Timer, Row(g, "Cooperative metamagic ends in").Kind);
        Assert.True(HasRow(g, "Lent by {0}"));
        pc.Locals.Floats[ForkIncantatrix.CoopUntilLocal] = (float)w.Time - 1;            // the round is over
        Assert.False(HasRow(ClassPanels.Incantatrix(w, pc)!, "Lent by {0}"));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        g = ClassPanels.Incantatrix(w, pc)!;
        Assert.Equal(ClassPanels.NotInClassic, Assert.Single(g.Rows).Value);
    }

    [DataFact]
    public void SuddenMetamagicShowsWhichWaitsOnTheNextSpell()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Scholar");
        var w = f.Server.World; var pc = a.Creature!;
        pc.Feats.AddRange([SuddenMaximize, SuddenEmpower, ForkMetaMagic.FeatNonlethal]);
        var g = ClassPanels.SuddenMetamagic(w, pc)!;
        Assert.False(Row(g, "Sudden Maximize").On);
        Assert.False(Row(g, "Nonlethal Substitution").On);
        pc.Locals.Ints[ForkMetaMagic.SuddenLocal] = Maximize;
        pc.Locals.Ints[ForkMetaMagic.NonlethalSwitch] = 1;
        g = ClassPanels.SuddenMetamagic(w, pc)!;
        Assert.True(Row(g, "Sudden Maximize").On);
        Assert.False(Row(g, "Sudden Empower").On);
        Assert.True(Row(g, "Nonlethal Substitution").On);
        Assert.Equal(SuddenMaximize, Row(g, "Sudden Maximize").Feat);

        // What goes to the client: groups of rows, kinds in lower case.
        string json = JsonSerializer.Serialize(ClassPanels.Wire(w, pc));
        Assert.Contains("\"id\":\"feats:sudden\"", json);
        Assert.Contains("\"kind\":\"toggle\"", json);
    }

    [DataFact]
    public void TheSpellbookArmsSuddenAndInstantMetamagicAndItsBarSlotsArmThemAgain()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Armer");
        var w = f.Server.World; var pc = a.Creature!;
        static JsonElement Book(World w, Creature pc) => JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, pc));
        Assert.Equal(JsonValueKind.Null, Book(w, pc).GetProperty("arm").ValueKind);        // nothing to arm
        pc.Feats.AddRange([SuddenMaximize, SuddenEmpower, MaximizeFeat, ForkIncantatrix.FeatInstant1]);
        var arm = Book(w, pc).GetProperty("arm");
        Assert.Equal(2, arm.GetProperty("sudden").GetArrayLength());
        Assert.All(arm.GetProperty("sudden").EnumerateArray(), x => Assert.False(x.GetProperty("on").GetBoolean()));
        var inst = Assert.Single(arm.GetProperty("instant").EnumerateArray());
        Assert.Contains(inst.GetProperty("choices").EnumerateArray(), c => c.GetProperty("sub").GetInt32() == ForkIncantatrix.SubMeta + Maximize);
        Assert.Equal(0, arm.GetProperty("instantSub").GetInt32());

        string before = SpellbookRequests.Signature(w, pc);
        pc.Locals.Ints[ForkMetaMagic.SuddenLocal] = Maximize;
        pc.Locals.Ints[ForkIncantatrix.InstantLocal] = Maximize;
        Assert.NotEqual(before, SpellbookRequests.Signature(w, pc));                        // the book is sent again
        var (sudden, instant, instantSub, instantName) = OpenWinter.Client.Gameplay.ArmSlots.Read(Book(w, pc));
        Assert.True(sudden.Single(x => x.Feat == SuddenMaximize).On);
        Assert.False(sudden.Single(x => x.Feat == SuddenEmpower).On);
        Assert.Equal(ForkIncantatrix.SubMeta + Maximize, instantSub);
        Assert.NotEqual("", instantName);

        // A spell dragged now keeps what is armed; using that slot later sends only what isn't armed then.
        string arg = OpenWinter.Client.Gameplay.ArmSlots.Current(sudden, instant, instantSub);
        Assert.Equal($"arm:s{SuddenMaximize},i{ForkIncantatrix.FeatInstant1}/{ForkIncantatrix.SubMeta + Maximize}", arg);
        Assert.Empty(OpenWinter.Client.Gameplay.ArmSlots.Plan(arg, sudden, instant, instantSub).Send);              // all still armed
        var spent = sudden.Select(x => x with { On = false }).ToList();
        var plan = OpenWinter.Client.Gameplay.ArmSlots.Plan(arg, spent, instant, 0);
        Assert.Null(plan.NoUses);
        Assert.Equal([(SuddenMaximize, 0), (ForkIncantatrix.FeatInstant1, ForkIncantatrix.SubMeta + Maximize)], plan.Send);
        var none = spent.Select(x => x with { Left = 0 }).ToList();
        Assert.NotNull(OpenWinter.Client.Gameplay.ArmSlots.Plan(arg, none, instant, 0).NoUses);                        // no uses left: refused
        Assert.Equal(2, OpenWinter.Client.Gameplay.ArmSlots.Names(arg, sudden, instant).Count);
        Assert.Equal("", OpenWinter.Client.Gameplay.ArmSlots.Current(spent, instant, 0));
    }

    [DataFact]
    public void TheWarChanterPanelShowsWhatIsSungAndTheClassicRulesOnlyCastSongs()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Chanter");
        var w = f.Server.World; var pc = a.Creature!;
        foreach (int feat in new[] { 27006, 27007, ClassPanels.FeatRecklessPoints }) pc.Feats.Add(feat);

        var g = ClassPanels.WarChanter(w, pc)!;
        Assert.Equal(PanelRowKind.Toggle, Row(g, "Inspire Toughness").Kind);
        Assert.False(Row(g, "Inspire Toughness").On);
        Assert.Equal("0", Row(g, "Songs at once").Args[0]);
        Assert.Contains("ends the one you sing", Row(g, "Songs at once").Value);
        Assert.StartsWith("Not chosen yet", Row(g, "Your recklessness").Value);

        pc.Locals.Ints["WC19701ON"] = 1; pc.Locals.Ints["WC19701N"] = 3; pc.Locals.Ints["OW_WC_RECK"] = 4;   // stored + 1
        pc.Feats.Add(ClassPanels.FeatCombineSongs);
        g = ClassPanels.WarChanter(w, pc)!;
        Assert.True(Row(g, "Inspire Toughness").On);
        Assert.Equal("3", Row(g, "Inspire Toughness").Args[0]);
        Assert.False(Row(g, "Inspire Recklessness").On);
        Assert.Equal("1", Row(g, "Songs at once").Args[0]);
        Assert.Contains("Combine Songs", Row(g, "Songs at once").Value);
        Assert.Equal("3", Row(g, "Your recklessness").Args[0]);
        Assert.Equal(3, Row(g, "Recklessness -1").Arg);          // the number goes to the script stored + 1, as it keeps it
        Assert.Equal(1, Row(g, "No recklessness").Arg);
        Assert.Equal(0, Row(g, "Set your recklessness").Arg);    // the plain button still opens the script's window
        Assert.True(Row(g, "Recklessness -1").NoDrag);           // worked out from what you have now: not for the quickbar
        Assert.False(Row(g, "No recklessness").NoDrag);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        g = ClassPanels.WarChanter(w, pc)!;
        Assert.Equal(PanelRowKind.Action, Row(g, "Inspire Toughness").Kind);
        Assert.Equal("Lasts 10 rounds", Row(g, "Inspire Toughness").Value);
        Assert.False(HasRow(g, "Songs at once"));
    }

    [DataFact]
    public void TheIncantatrixPanelListsWhoSheCanLendMetamagicToAndWhichSummonsSheCanSnatch()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Lender"); var (b, _) = f.Join("Friend");
        var w = f.Server.World; var pc = a.Creature!; var friend = b.Creature!;
        pc.Feats.AddRange([MaximizeFeat, ForkIncantatrix.FeatCooperative, ForkIncantatrix.FeatSnatchSpell]);
        friend.Position = pc.Position + new System.Numerics.Vector3(30, 0, 0);

        var g = ClassPanels.Incantatrix(w, pc)!;
        Assert.Equal("No ally next to you", Row(g, "Lend metamagic to").Value);
        Assert.Equal("None within 30 feet", Row(g, "Summons to snatch").Value);

        friend.Position = pc.Position + new System.Numerics.Vector3(1, 0, 0);
        var enemy = w.Creatures.FromBlueprint("nw_goblina")!;
        var summon = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(enemy, pc.Area!, pc.Position + new System.Numerics.Vector3(8, 0, 0), 0);
        w.AddToArea(summon, pc.Area!, pc.Position + new System.Numerics.Vector3(5, 0, 0), 0);
        summon.Master = enemy.Id;
        summon.AssociateType = OpenWinter.Game.Scripting.EffectConstants.Of(w)["ASSOCIATE_TYPE_SUMMONED"];

        g = ClassPanels.Incantatrix(w, pc)!;
        var lend = g.Rows.Where(r => r.Label == "Lend metamagic to {0}").ToList();
        Assert.Contains(lend, r => r.Target == friend.Id && r.Feat == ForkIncantatrix.FeatCooperative);
        Assert.DoesNotContain(lend, r => r.Target == pc.Id || r.Target == summon.Id);           // not herself, not a far one
        var snatch = Row(g, "Snatch {0} from {1}: d20+{2} against d20+{3}");
        Assert.Equal(summon.Id, snatch.Target);
        Assert.Equal(ForkIncantatrix.FeatSnatchSpell, snatch.Feat);
        Assert.Equal(4, snatch.Args.Length);
        Assert.Equal(summon.Id, (uint)snatch.Wire().GetType().GetProperty("target")!.GetValue(snatch.Wire())!);   // goes to the client
        // Metamagic effect: the lasting spell on a creature next to her, and a lasting area within reach.
        pc.Feats.AddRange([12, ForkIncantatrix.FeatMetamagicEffect]);                          // Extend Spell
        Assert.Equal("None", Row(ClassPanels.Incantatrix(w, pc)!, "Lasting spells next to you").Value);
        friend.Effects.Add(new Effect { SpellId = 0, DurationType = EffectConstants.Of(w).Temporary });
        g = ClassPanels.Incantatrix(w, pc)!;
        var lengthen = Row(g, "Lengthen {0} on {1}: Spellcraft DC {2}");
        Assert.Equal(friend.Id, lengthen.Target);
        Assert.Equal(ForkIncantatrix.Dc(Math.Max(0, OpenWinter.Game.Spells.SpellTable.Innate(w, 0)) + ForkMetaMagic.TotalCost(w, pc, 2)).ToString(), lengthen.Args[2]);
        Assert.False(HasRow(g, "Lasting spells next to you"));
        var area = new AreaOfEffect { SpellId = 0, ExpiresAt = w.Time + 60 };
        w.AddToArea(area, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        var spot = Row(ClassPanels.Incantatrix(w, pc)!, "Lengthen the {0} area: Spellcraft DC {1}");
        Assert.Equal(3, spot.At.Length);
        Assert.Equal(0u, spot.Target);
    }

    [DataFact]
    public void SwitchFeatsTellTheActionBarWhetherTheyAreOn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Switches");
        var w = f.Server.World; var pc = a.Creature!;

        Assert.False(ClassPanels.FeatState(w, pc, 27011).On);                                   // a song not sung
        pc.Locals.Ints["WC19705ON"] = 1; pc.Locals.Ints["WC19705N"] = 4; pc.Locals.Ints["WC19705BEST"] = 6;
        var song = ClassPanels.FeatState(w, pc, 27011);
        Assert.True(song.On);
        Assert.Equal(["4", "6"], song.Args);
        Assert.Contains("best base attack", song.State);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;                                           // classic songs are cast, not switched
        Assert.False(ClassPanels.FeatState(w, pc, 27011).On);
        Assert.False(ClassPanels.FeatState(w, pc, ClassPanels.FeatOtherEnd).On);
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");

        Assert.Equal("Extra attacks and throws use this end", ClassPanels.FeatState(w, pc, ClassPanels.FeatOtherEnd).State);
        pc.Locals.Ints[ForkClassRules.EndLocal] = 1;
        Assert.True(ClassPanels.FeatState(w, pc, ClassPanels.FeatOtherEnd).On);
        pc.Locals.Ints[ForkClassRules.TripDropLocal] = 1;
        Assert.True(ClassPanels.FeatState(w, pc, ClassPanels.FeatTripDrop).On);

        Assert.False(ClassPanels.FeatState(w, pc, 27441).On);                                    // Sudden Maximize
        pc.Locals.Ints[ForkMetaMagic.SuddenLocal] = 4;
        Assert.True(ClassPanels.FeatState(w, pc, 27441).On);
        Assert.False(ClassPanels.FeatState(w, pc, 27440).On);
        Assert.False(ClassPanels.FeatState(w, pc, 27025).On);                                    // not in a bear form
        Assert.Equal("", ClassPanels.FeatState(w, pc, 0).State);                                 // not a switch
    }

    [DataFact]
    public void TheSwitchesPanelShowsEveryClassSwitchAndTheActionBarAgrees()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Flipper");
        var w = f.Server.World; var pc = a.Creature!;
        Assert.Null(ClassPanels.Switches(w, pc));
        foreach (int feat in new[] { ForkClassRules.FeatBleeding, ClassPanels.FeatFuriousAssault, ClassPanels.FeatSavantDig, ClassPanels.FeatCerebralImmunity,
            ClassPanels.FeatFearAura, ClassPanels.FeatHunterDetect, ClassPanels.FeatWithstand })
            pc.Feats.Add(feat);

        var g = ClassPanels.Switches(w, pc)!;
        Assert.False(Row(g, "Bleeding Wound").On);
        Assert.False(Row(g, "Furious Assault").On);
        Assert.True(Row(g, "Cerebral Immunity").On);                       // holds off until let through
        Assert.True(Row(g, "Aura of Fear").On);                            // spread until held in
        Assert.Equal("Takes whichever is likelier", Row(g, "Withstand").Value);
        Assert.All(g.Rows, r => Assert.Equal(PanelRowKind.Toggle, r.Kind));

        pc.Locals.Ints[ForkClassRules.BleedModeLocal] = 1; pc.Locals.Ints[CreatureRules.BurrowingLocal] = 1;
        pc.Locals.Ints[ForkPsiClassRules.OpenMindLocal] = 1; pc.Locals.Ints["ZH_AP_AURA_OFF"] = 1; pc.Locals.Ints["ZH_HD_ON"] = 1;
        pc.Locals.Ints[KensaiRules.WithstandLocal] = 2;
        g = ClassPanels.Switches(w, pc)!;
        Assert.True(Row(g, "Bleeding Wound").On);
        Assert.Equal("Under the ground", Row(g, "Move through earth and stone").Value);
        Assert.False(Row(g, "Cerebral Immunity").On);
        Assert.False(Row(g, "Aura of Fear").On);
        Assert.True(Row(g, "Detect Undead").On);
        Assert.Equal("Always a Reflex save", Row(g, "Withstand").Value);
        Assert.True(ClassPanels.FeatState(w, pc, ForkClassRules.FeatBleeding).On);
        Assert.False(ClassPanels.FeatState(w, pc, ClassPanels.FeatFearAura).On);
        Assert.Contains(ClassPanels.Describe(w, pc), x => x.Id == "class:switches");
    }

    [DataFact]
    public void TheExoticWeaponMasterSwitchesFollowTheModeAndTheLocals()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Master");
        var w = f.Server.World; var pc = a.Creature!;
        foreach (int feat in new[] { ClassPanels.FeatEwmFlurry, ClassPanels.FeatOtherEnd, ClassPanels.FeatTripDrop, ForkClassRules.FeatTurnDoubleWeapon }) pc.Feats.Add(feat);

        var g = ClassPanels.ExoticWeaponMaster(w, pc)!;
        Assert.False(Row(g, "Flurry of Strikes").On);
        Assert.False(Row(g, "Extra attacks and throws use the other end").On);
        Assert.False(Row(g, "Drop the weapon when a trip fails").On);

        pc.ActionModes.Add(CombatK.ModeFlurry); pc.Locals.Ints[ForkClassRules.EndLocal] = 1; pc.Locals.Ints[ForkClassRules.TripDropLocal] = 1;
        g = ClassPanels.ExoticWeaponMaster(w, pc)!;
        Assert.True(Row(g, "Flurry of Strikes").On);
        Assert.True(Row(g, "Extra attacks and throws use the other end").On);
        Assert.True(Row(g, "Drop the weapon when a trip fails").On);
        Assert.Equal("", Row(g, "Turn the double weapon round").Disabled);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;                                   // one weapon, one set of properties
        g = ClassPanels.ExoticWeaponMaster(w, pc)!;
        Assert.False(Row(g, "Extra attacks and throws use the other end").On);
        Assert.Equal(-1, Row(g, "Extra attacks and throws use the other end").Feat);
        Assert.Equal("The classic rules don't tell a weapon's two ends apart.", Row(g, "Turn the double weapon round").Disabled);
    }

    [DataFact]
    public void TheSoulknifeSoulbowHunterAndAscendantPanelsReadTheirState()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Psion");
        var w = f.Server.World; var pc = a.Creature!;
        Assert.Null(ClassPanels.Soulknife(w, pc));
        pc.Feats.Add(SoulknifeRules.FeatMindBlade);
        var g = ClassPanels.Soulknife(w, pc)!;
        Assert.StartsWith("Not formed", Row(g, "Mind blade").Value);
        Assert.Equal(SoulknifeRules.FeatMindBlade, Row(g, "Form the mind blade").Feat);

        Assert.Null(ClassPanels.Soulbow(w, pc));
        pc.Feats.Add(SoulbowRules.FeatMindArrow); pc.Feats.Add(SoulbowRules.FeatPhaseArrow);
        Assert.Equal("Not nocked", Row(ClassPanels.Soulbow(w, pc)!, "Phase arrow").Value);
        pc.Locals.Ints[SoulbowRules.PhaseLocal] = 1;
        Assert.StartsWith("Nocked", Row(ClassPanels.Soulbow(w, pc)!, "Phase arrow").Value);

        Assert.Null(ClassPanels.HunterOfTheDead(w, pc));
        pc.Feats.Add(HunterOfTheDeadRules.FeatSealed);
        g = ClassPanels.HunterOfTheDead(w, pc)!;
        Assert.Equal("Not borne", Row(g, "Scar of Unlife").Value);
        Assert.StartsWith("Negative levels go after a day", Row(g, "Sealed Life").Value);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal("Negative levels don't take hold", Row(ClassPanels.HunterOfTheDead(w, pc)!, "Sealed Life").Value);
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");

        Assert.Null(ClassPanels.DragonAscendant(w, pc));
        pc.Feats.Add(ForkDragons.FeatIronMind);
        Assert.Contains("Mind-affecting effects", Row(ClassPanels.DragonAscendant(w, pc)!, "Immune to").Items);
    }

    [DataFact]
    public void TheOccultSlayerPanelReadsItsState()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Slayer");
        var w = f.Server.World; var pc = a.Creature!;
        Assert.Null(ClassPanels.OccultSlayer(w, pc));
        pc.Feats.Add(OccultSlayerRules.FeatBond); pc.Feats.Add(OccultSlayerRules.FeatVicious); pc.Feats.Add(ClassPanels.FeatOccultBlank);
        pc.Equipment.Remove(EquipSlot.RightHand);
        var g = ClassPanels.OccultSlayer(w, pc)!;
        Assert.Equal("Hold a weapon to bond it", Row(g, "Weapon Bond").Value);
        Assert.Equal(OccultSlayerRules.FeatVicious, Row(g, "Ready a Vicious Strike").Feat);
        Assert.False(Row(g, "Blank Thoughts").On);
        pc.Effects.Add(new Effect { Tag = OccultSlayerRules.BlankTag, DurationType = 2 });
        Assert.True(Row(ClassPanels.OccultSlayer(w, pc)!, "Blank Thoughts").On);
    }

    [DataFact]
    public void ThePrc35PanelShowsTheButtonsAndWhatIsRunning()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Bowman");
        var w = f.Server.World; var pc = a.Creature!;
        Assert.Null(ClassPanels.Bowman(w, pc));
        pc.Feats.Add(ClassPanels.FeatBowmanFocus); pc.Feats.Add(ClassPanels.FeatBloodPoison);
        var g = ClassPanels.Bowman(w, pc)!;
        Assert.Equal(ClassPanels.FeatBowmanFocus, Row(g, "Hold your breath and focus").Feat);
        Assert.Equal(ClassPanels.FeatBloodPoison, Row(ClassPanels.BloodArcher(w, pc)!, "Coat a weapon with poisonous blood").Feat);
        Assert.False(HasRow(g, "Archer's Focus"));
        pc.Effects.Add(new Effect { SpellId = 19990, DurationType = 1, ExpiresAt = w.Time + 30 });
        Assert.True(HasRow(ClassPanels.Bowman(w, pc)!, "Archer's Focus"));
    }

    [DataFact]
    public void TheBearWarriorElocaterAndKensaiPanelsReadTheirState()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Bear");
        var w = f.Server.World; var pc = a.Creature!;
        pc.Feats.Add(27025);
        var g = ClassPanels.BearWarrior(w, pc)!;
        Assert.Equal("Not raging", Row(g, "Rage").Value);
        Assert.Equal("Only while you rage.", Row(g, "Black bear form").Disabled);
        pc.Effects.Add(new Effect { SpellId = CreatureRules.BarbarianRageSpell, DurationType = 1, ExpiresAt = w.Time + 30 });
        g = ClassPanels.BearWarrior(w, pc)!;
        Assert.Equal(PanelRowKind.Timer, Row(g, "Rage ends in").Kind);
        Assert.Equal("", Row(g, "Black bear form").Disabled);

        Assert.Null(ClassPanels.Elocater(w, pc));
        pc.Feats.Add(27029); pc.Feats.Add(27030);
        Assert.Equal("4", Row(ClassPanels.Elocater(w, pc)!, "Opportunistic strike").Args[0]);   // the better of the two

        Assert.Null(ClassPanels.Kensai(w, pc));
        pc.Feats.Add(KensaiRules.FeatSignature); pc.Feats.Add(ClassPanels.FeatKensaiSurge);
        var k = w.Clock; int hours = ((k.Year * 12 + k.Month) * 28 + k.Day) * 24 + k.Hour;
        pc.Locals.Ints["ZH_KS_SURGES"] = 2; pc.Locals.Ints["ZH_KS_SURGE_AT"] = hours;
        g = ClassPanels.Kensai(w, pc)!;
        Assert.True(HasRow(g, "Oath"));
        Assert.Equal("25", Row(g, "Power Surge check").Args[0]);
        if (Row(g, "Oath").Value == "Kept")
        {
            Assert.Equal(3, Row(g, "Signature weapon: bare hands").Arg);           // empty hands: only the bare-hands pick
            Assert.False(HasRow(g, "Signature weapon: the main-hand weapon"));
        }
        else Assert.False(HasRow(g, "Signature weapon: bare hands"));
        pc.Locals.Ints["ZH_KS_SURGE_AT"] = hours - 25;     // a day later the script starts over
        Assert.Equal("15", Row(ClassPanels.Kensai(w, pc)!, "Power Surge check").Args[0]);
        pc.Effects.Add(new Effect { Tag = "ZH_KS_SURGE", DurationType = 1, ExpiresAt = w.Time + 12 });
        Assert.True(HasRow(ClassPanels.Kensai(w, pc)!, "Power Surge (+8 Strength) ends in"));
    }

    [DataFact]
    public void TheSpellthiefPanelShowsWhatIsStolenAndTurnsOffWithoutAsking()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Thief");
        var w = f.Server.World; var pc = a.Creature!; var ints = pc.Locals.Ints; var floats = pc.Locals.Floats;
        Assert.Null(ClassPanels.Spellthief(w, pc));
        foreach (int feat in new[] { ClassPanels.FeatStealSpell, ClassPanels.FeatStealResistance, ClassPanels.FeatCastStolen, ClassPanels.FeatAbsorbSpell }) pc.Feats.Add(feat);
        var g = ClassPanels.Spellthief(w, pc)!;
        Assert.False(Row(g, "Steal Spell").On); Assert.Equal(-1, Row(g, "Steal Spell").Sub);   // off: the choices are asked for
        Assert.True(Row(g, "Absorb Spell").On);                                         // on unless turned off
        Assert.False(HasRow(g, "Let all stolen spells go"));
        Assert.Equal("You don't have this ability yet.", Row(g, "Steal Spell Resistance").Value);   // not there yet: it says so
        Assert.Equal(pc.Classes.Sum(c => c.Level), Row(g, "Stolen spell levels held").Max);

        ints["OW_STH_MODE"] = 3; ints["OW_STH_ENERGY"] = 256; ints["OW_STH_NOABSORB"] = 1; ints["OW_STH_FUEL"] = 1;
        ints["OW_STH_N"] = 3;
        void Hold(int i, int id, int level, int kind, float end) { ints[$"OW_STH_{i}_ID"] = id; ints[$"OW_STH_{i}_SPELL"] = 58; ints[$"OW_STH_{i}_LEVEL"] = level; ints[$"OW_STH_{i}_KIND"] = kind; floats[$"OW_STH_{i}_END"] = end; }
        Hold(0, 7, 3, 0, (float)w.Time + 60); Hold(1, 8, 1, 1, (float)w.Time + 60);     // the second is a spell-like ability: against no limit
        Hold(2, 9, 2, 0, (float)w.Time - 1);                                            // gone
        floats["OW_STH_RES_END"] = (float)w.Time + 30; ints["OW_STH_RES_TYPE"] = 32; ints["OW_STH_RES_AMOUNT"] = 20;
        g = ClassPanels.Spellthief(w, pc)!;
        Assert.True(Row(g, "Steal Energy Resistance").On); Assert.Equal(0, Row(g, "Steal Energy Resistance").Sub);   // on: no choice, so it goes off
        Assert.StartsWith("On (Fire first)", Row(g, "Steal Energy Resistance").Value);
        Assert.False(Row(g, "Absorb Spell").On);
        Assert.True(Row(g, "Spend stolen spells before your own slots").On);
        Assert.Equal(3, Row(g, "Stolen spell levels held").Current);
        Assert.Equal(new[] { 0x30000007, 0x30000008 }, g.Rows.Where(r => r.Label == "Cast {0}").Select(r => r.Sub));
        Assert.True(HasRow(g, "Let all stolen spells go"));
        // Dragged to the quickbar, a held spell is kept by its spell number, not as this one theft.
        Assert.All(g.Rows.Where(r => r.Label == "Cast {0}"), r => Assert.Equal(OpenWinter.Client.Gameplay.StolenSlots.Sub(58), r.DragSub));
        Assert.Equal("20", Row(g, "Stolen resistance: Cold").Args[0]);
    }

    [Fact]
    public void AStolenSpellsBarSlotKeepsTheSpellAndCastsWhicheverTheftIsHeldNow()
    {
        int slot = OpenWinter.Client.Gameplay.StolenSlots.Sub(18);
        Assert.True(OpenWinter.Client.Gameplay.StolenSlots.Is(slot));
        Assert.Equal(18, OpenWinter.Client.Gameplay.StolenSlots.Spell(slot));
        Assert.False(OpenWinter.Client.Gameplay.StolenSlots.Is(0x30000007)); // the server's sub for one theft
        Assert.False(OpenWinter.Client.Gameplay.StolenSlots.Is(0));
        var held = new List<OpenWinter.Client.Gameplay.HeldStolen> { new(107, 0x30000003, 1, true), new(18, 0x30000004, 3, true), new(18, 0x30000009, 3, false) };
        Assert.Equal(0x30000009, OpenWinter.Client.Gameplay.StolenSlots.Pick(held, 18)!.Value.Sub); // a real spell before a spell-like one
        Assert.Equal(0x30000003, OpenWinter.Client.Gameplay.StolenSlots.Pick(held, 107)!.Value.Sub);
        Assert.Null(OpenWinter.Client.Gameplay.StolenSlots.Pick(held, 25));
        // Stolen again later under a new theft ID: the same slot finds it.
        Assert.Equal(0x30000012, OpenWinter.Client.Gameplay.StolenSlots.Pick([new(25, 0x30000012, 2, false)], OpenWinter.Client.Gameplay.StolenSlots.Spell(slot + 7))!.Value.Sub);
    }

    [DataFact]
    public void TheSpellbookHasAPageOfStolenSpellsThatCastThroughTheFeat()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Thief");
        var w = f.Server.World; var pc = a.Creature!; var ints = pc.Locals.Ints; var floats = pc.Locals.Floats;
        static JsonElement Book(World w, Creature pc) => JsonSerializer.SerializeToElement(SpellbookRequests.Describe(w, pc));
        Assert.Equal(JsonValueKind.Null, Book(w, pc).GetProperty("stolen").ValueKind);   // no page without stolen spells
        pc.Feats.Add(ClassPanels.FeatStealSpell);
        string before = SpellbookRequests.Signature(w, pc);
        ints["OW_STH_N"] = 2;
        ints["OW_STH_0_ID"] = 7; ints["OW_STH_0_SPELL"] = 58; ints["OW_STH_0_LEVEL"] = 3; ints["OW_STH_0_CL"] = 9; floats["OW_STH_0_END"] = (float)w.Time + 60;
        ints["OW_STH_1_ID"] = 8; ints["OW_STH_1_SPELL"] = 27; ints["OW_STH_1_LEVEL"] = 2; floats["OW_STH_1_END"] = (float)w.Time - 1;   // gone
        Assert.NotEqual(before, SpellbookRequests.Signature(w, pc));                          // so the book is sent again
        var book = Book(w, pc);
        var stolen = book.GetProperty("stolen");
        Assert.Equal(ClassPanels.FeatCastStolen, stolen.GetProperty("feat").GetInt32());
        Assert.False(stolen.GetProperty("canCast").GetBoolean());                              // not until the feat is had
        var only = Assert.Single(stolen.GetProperty("spells").EnumerateArray());
        Assert.Equal(0x30000007, only.GetProperty("sub").GetInt32());
        Assert.Equal(58, only.GetProperty("spell").GetInt32());
        Assert.Equal(3, only.GetProperty("level").GetInt32());
        Assert.Equal(9, only.GetProperty("casterLevel").GetInt32());
        Assert.InRange(only.GetProperty("left").GetInt32(), 59, 60);
        Assert.Contains(book.GetProperty("info").EnumerateArray(), i => i.GetProperty("spell").GetInt32() == 58);   // its name and icon
        pc.Feats.Add(ClassPanels.FeatCastStolen);
        Assert.True(Book(w, pc).GetProperty("stolen").GetProperty("canCast").GetBoolean());
    }

    [DataFact]
    public void TheExorcistCountsByTheWeekTheServantFliesAndTheAbolethListsItsThralls()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Priest"); var (b, _) = f.Join("Thrall");
        var w = f.Server.World; var pc = a.Creature!; var thrall = b.Creature!;
        pc.Feats.Add(ClassPanels.FeatDispelEvil);
        var g = ClassPanels.SacredExorcist(w, pc)!;
        Assert.Equal(1, Row(g, "Dispel Evil left this week").Max);
        Assert.Equal(1, Row(g, "Dispel Evil left this week").Current);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(HasRow(ClassPanels.SacredExorcist(w, pc)!, "Dispel Evil left today"));
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");

        pc.Feats.Add(ClassPanels.FeatRainbowWings);
        g = ClassPanels.RainbowServant(w, pc)!;
        Assert.False(Row(g, "Rainbow Wings").On);
        pc.Effects.Add(new Effect { Tag = "ZH_Wings", DurationType = 1, ExpiresAt = w.Time + 60 });
        g = ClassPanels.RainbowServant(w, pc)!;
        Assert.True(Row(g, "Rainbow Wings").On);
        Assert.Equal("", Row(g, "Rainbow Wings").Disabled);                             // it can always be used to land
        Assert.True(HasRow(g, "Wings fade in"));

        // A detection's result shows only once its script has written one down.
        pc.Feats.Add(ClassPanels.FeatRsDetectChaos);
        Assert.False(HasRow(ClassPanels.RainbowServant(w, pc)!, "Chaos found"));
        pc.Locals.Ints["OW_DET19725N"] = 1;
        Assert.Equal("Nothing within 60 feet", Row(ClassPanels.RainbowServant(w, pc)!, "Chaos found").Value);
        pc.Locals.Ints["OW_DET19725N"] = 3; pc.Locals.Strings["OW_DET19725_0"] = "Imp"; pc.Locals.Strings["OW_DET19725_1"] = "Slaad";
        Assert.Equal(["Imp", "Slaad"], Row(ClassPanels.RainbowServant(w, pc)!, "Chaos found").Items);

        pc.Feats.Add(ClassPanels.FeatEnslave);
        g = ClassPanels.SavantAboleth(w, pc)!;
        Assert.Equal("None", Row(g, "Your thralls").Value);
        Assert.Equal("30", Row(g, "Enslavement").Args[0]);
        thrall.Effects.Add(new Effect { Tag = "ZH_ENSLAVED", DurationType = 2, Creator = pc.Id });
        pc.Feats.Add(ClassPanels.FeatFarEnslave);
        g = ClassPanels.SavantAboleth(w, pc)!;
        Assert.Single(Row(g, "Your thralls").Items);
        Assert.Contains(thrall.CurrentHitPoints + "/" + CreatureRules.MaxHitPoints(w, thrall), Row(g, "Your thralls").Items[0]);   // its hit points
        Assert.Equal([thrall.Area == pc.Area ? thrall.Id : 0u], Row(g, "Your thralls").Objects);                                  // what a click selects
        Assert.Equal("60", Row(g, "Enslavement").Args[0]);
    }

    /// <summary>The notifies of one kind the client got since the last call.</summary>
    static List<JsonElement> Notifies(OpenWinter.Net.LoopbackConnection client, string kind)
    {
        var list = new List<JsonElement>();
        foreach (var m in ModuleTransitionTests.Fixture.Drain(client))
        {
            var r = new OpenWinter.Net.MessageReader(m);
            if (r.Type != OpenWinter.Net.MessageType.Notify) continue;
            var n = OpenWinter.Net.NotifyMessage.Read(r);
            if (n.Kind == kind) list.Add(JsonDocument.Parse(n.Json).RootElement);
        }
        return list;
    }

    [DataFact]
    public void ThePanelIsSentOnceAskedAndAgainOnlyWhenItChanges()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, client) = f.Join("Asker");
        var pc = a.Creature!;
        void Tick(int frames) { for (int i = 0; i < frames; i++) f.Server.Tick(1f / 30); }
        bool Kensai(JsonElement panel) => panel.GetProperty("groups").EnumerateArray().Any(x => x.GetProperty("id").GetString() == "class:kensai");

        Tick(40);
        Assert.Empty(Notifies(client, ClassPanels.NotifyKind));                                // nobody asked yet

        client.Send(new OpenWinter.Net.ClientRequestMessage { Kind = ClassPanels.NotifyKind, Json = "" }.Write());
        Tick(1);
        var first = Assert.Single(Notifies(client, ClassPanels.NotifyKind));
        Assert.False(Kensai(first));

        pc.Feats.Add(KensaiRules.FeatSignature);
        Tick(40);
        Assert.True(Kensai(Assert.Single(Notifies(client, ClassPanels.NotifyKind))));

        Tick(40);
        Assert.Empty(Notifies(client, ClassPanels.NotifyKind));                                // nothing changed, nothing sent
    }
    [DataFact]
    public void TheLycanthropePanelShowsTheFormTheMoonAndTheChangeCost()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, _) = f.Join("Wolf");
        var w = f.Server.World; var pc = a.Creature!;
        Assert.Null(ClassPanels.Lycanthrope(w, pc));                                           // no template, no panel

        pc.Locals.Strings[ForkTemplates.ListLocal] = "LycanAcqWolf";
        pc.Feats.AddRange([ClassPanels.FeatLycanHybrid, ClassPanels.FeatLycanAnimal, ClassPanels.FeatLycanHuman]);
        var g = ClassPanels.Lycanthrope(w, pc)!;
        Assert.Equal("Human form", Row(g, "Form").Value);
        Assert.Equal("Moon", Row(g, "Moon").Label);
        Assert.Contains("back to human", Row(g, "Control Shape").Value);
        Assert.Equal("You are already in that form.", Row(g, "Human form").Disabled);
        Assert.Equal("", Row(g, "Hybrid form").Disabled);

        pc.Locals.Strings[ForkForms.FormLocal] = "AcqWolfHybrid";
        g = ClassPanels.Lycanthrope(w, pc)!;
        Assert.Equal("Hybrid form", Row(g, "Form").Value);
        Assert.Equal("You are already in that form.", Row(g, "Hybrid form").Disabled);
        Assert.Equal("", Row(g, "Human form").Disabled);

        pc.Locals.Strings[ForkTemplates.ListLocal] = "LycanNatWolf";                           // born to it: no check
        Assert.Equal("You change at will.", Row(ClassPanels.Lycanthrope(w, pc)!, "Control Shape").Value);
    }

    [DataFact]
    public void TheClassQuestsGroupReadsTheLedgerAndOffersTheWayIn()
    {
        const string table = "2DA V2.0\n\n    Quest    Class    Title    Desc    Progress    Steps    Done    Feat    NeedFeat\n0    testq    0    ****    ****    ****    2    ****    27520    ****\n";
        OpenWinter.Aurora.Resources.ResMan.BuiltInTables["fork_questrow"] = _ => table;
        try
        {
            using var f = new ModuleTransitionTests.Fixture();
            var (session, _) = f.Join("Quester");
            var w = f.Server.World; var pc = session.Creature!;
            var g = ClassPanels.ClassQuests(w, pc)!;
            Assert.Equal("Go to the trial", g.Rows.Last().Label);
            Assert.Equal(27520, g.Rows.Last().Feat);                                    // the button is on offer before the quest is taken
            Assert.True(ClassPanels.Offers(w, pc, 27520));
            Assert.False(ClassPanels.Offers(w, pc, 27521));                             // a feat no button offers can't be asked for
            var ledger = new Item { Tag = ClassPanels.QuestLedgerTag };
            ledger.Locals.Ints["ZQ_testq"] = 2;
            pc.Equipment[EquipSlot.Neck] = ledger;
            g = ClassPanels.ClassQuests(w, pc)!;
            Assert.DoesNotContain(g.Rows, r => r.Kind == PanelRowKind.Action);          // done: no way in
        }
        finally { OpenWinter.Aurora.Resources.ResMan.BuiltInTables.TryRemove("fork_questrow", out _); }
    }

    [DataFact]
    public void EveryClassGetsAPageOfItsOwnWithLevelButtonsAndATone()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Barb");
        var w = f.Server.World; var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 0, Level = 6 });                      // Barbarian: no section of its own
        var table = CreatureRules.ClassTable(w, 0, "FeatsTable");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "List", -1) == 3 && table.GetInt(i, "GrantedOnLevel", 99) <= 6 && table.GetInt(i, "FeatIndex", -1) is >= 0 and var feat && !pc.Feats.Contains(feat)) pc.Feats.Add(feat);
        var g = ClassPanels.Describe(w, pc).Single(x => x.Id.StartsWith(ClassPanels.GenericPrefix));
        Assert.Equal("martial", g.Tone);
        Assert.Equal("6", Row(g, "Class level").Args[0]);
        Assert.Contains(g.Rows, r => r.Kind == PanelRowKind.Action && r.Feat >= 0);       // the rage: a button
        Assert.Equal(g.Rows.Where(r => r.Feat >= 0).Select(r => r.Feat).Distinct().Count(), g.Rows.Count(r => r.Feat >= 0));   // none twice
    }

    [DataFact]
    public void AClassWithItsOwnSectionAlsoNamesWhatIsAlwaysInEffect()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Own");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new OpenWinter.Game.Persistence.MemorySource("own section");
        void Table(string name, string text) => source.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes(text.Replace("|", ((char)10).ToString())));
        Table("classes", "2DA V2.0||   Label Name PlayerClass FeatsTable PreReqTable|0 BearWarrior 16000000 1 zct_own ****|");
        Table("zct_own", "2DA V2.0||   FeatIndex GrantedOnLevel List|0 0 1 3|1 27025 1 3|");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 0, Level = 1 });
        pc.Feats.Add(0); pc.Feats.Add(27025);
        var groups = ClassPanels.Describe(w, pc);
        Assert.DoesNotContain(groups, x => x.Id.StartsWith(ClassPanels.GenericPrefix));
        var g = groups.Single(x => x.Title == "Bear Warrior");
        Assert.Single(Row(g, "Always in effect").Items);   // the passive one; the rage the section already has is left out
    }

    [Fact]
    public void AnAbilityThatComesInStepsIsNamedOnce() =>
        Assert.Equal(["Scales +2", "Uncanny Dodge II", "偷袭（+2d6）", "擅长武器（军用）"], ClassPanels.Highest(
            [("Scales +1", 1), ("Scales +2", 5), ("Uncanny Dodge I", 2), ("Uncanny Dodge II", 5), ("偷袭（+1d6）", 1), ("偷袭（+2d6）", 3), ("擅长武器（军用）", 1)]));

    [Fact]
    public void AMissingDeedDoesNotHideTheQuestThatGivesIt()
    {
        var deed = new OpenWinter.Game.Progression.ClassPrerequisite { Row = 0, Type = "DEED", Met = false };
        var skill = new OpenWinter.Game.Progression.ClassPrerequisite { Row = 1, Type = "SKILL", Met = true };
        Assert.True(ClassPanels.QuestOpen([deed, skill]));
        skill.Met = false;
        Assert.False(ClassPanels.QuestOpen([deed, skill]));                                  // anything else still missing keeps it hidden
    }

    [DataFact]
    public void TheDeedsListSaysHowFarEachHasCome()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Deeds");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new OpenWinter.Game.Persistence.MemorySource("class deeds");
        void Table(string name, string text) => source.Set(OpenWinter.Aurora.Resources.ResKey.Of(name, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes(text.Replace("|", ((char)10).ToString())));
        Table("classes", "2DA V2.0||   Label Name PlayerClass PreReqTable|0 Delver 1 1 zdp_delv|1 Slayer 1 1 zdp_kill|2 Hidden 1 1 zdp_skill|3 Plain 1 1 ****|");
        Table("zdp_delv", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Under UNDERGROUND 0 ****|");
        Table("zdp_kill", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Kills DEED THRICE ****|");
        Table("zdp_skill", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Kills DEED THRICE ****|1 Bab BAB 30 ****|");
        Table("fork_deed", "2DA V2.0||   Deed Event Param Count Party Area Text|0 THRICE KillType tag:fiend 3 0 1 ****|");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 3, Level = 5 });

        var g = ClassPanels.ClassDeeds(w, pc)!;
        Assert.Equal(2, g.Rows.Count(r => r.Label == "Class"));                       // the third class lacks something else and has no tally yet
        Assert.Contains(g.Rows, r => r.Label == "Underground experience this week" && r.Args[0] == "0");
        Assert.Contains(g.Rows, r => r.Label == "Days without sunlight" && r.Args[1] == "336");
        Assert.Contains(g.Rows, r => r.Label == "Deed progress" && r.Args.SequenceEqual(new[] { "0", "3" }));
        Assert.Contains(g.Rows, r => r.Label == "Deed asked" && r.Value == "Slay a creature of the kind the class asks for.");

        pc.Locals.Ints[ForkDeedTable.Local("THRICE") + ForkDeedTable.CountSuffix] = 2;
        g = ClassPanels.ClassDeeds(w, pc)!;
        Assert.Equal(3, g.Rows.Count(r => r.Label == "Class"));                       // a tally begun shows the class too
        Assert.Contains(g.Rows, r => r.Label == "Deed progress" && r.Args.SequenceEqual(new[] { "2", "3" }));

        Assert.True(ForkDeedTable.Mark(w, pc, "THRICE"));
        g = ClassPanels.ClassDeeds(w, pc)!;
        Assert.Contains(g.Rows, r => r.Label == "Deed progress" && r.Value == "Done");
    }
}
