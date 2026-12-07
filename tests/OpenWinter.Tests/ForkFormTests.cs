using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 363: forms of a creature (fork_form), keep and poly modes.</summary>
public class ForkFormTests
{
    const string Table =
        "  Label Mode Poly Appearance Size Str Dex Con NatAC DR DRBypass Resist Feats Natural Specials Cast Gear Control Rest\n" +
        "0 Hybrid keep **** 5 4 4 2 0 2 5 silver fire:5 **** **** regen OW_NO_VERBAL keep **** stay\n" +
        "1 Beast keep **** 6 4 2 2 1 **** **** **** **** **** **** **** **** **** ****\n" +
        "2 Wolfpoly poly 2 **** **** **** **** **** **** **** **** **** **** **** **** **** **** ****\n" +
        "3 Bearpoly poly 2 **** **** 16 2 8 **** **** **** **** **** **** OW_GRAB=1;OW_POUNCE=1 **** **** **** ****\n" +
        "4 Bigcat keep **** 7 6 **** **** **** **** **** **** **** **** **** OW_RAKE=1d8;OW_TRIP_BITE=1;OW_X= **** ruin_if_bigger **** ****\n" +
        "5 Snake keep **** 8 0 **** **** **** **** **** **** **** **** **** **** **** drop_worn **** ****\n";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Formed");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("forms363");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkForms.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + Table));
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n  Label LA Kind Forms FormDR Control\n0 Lycan 0 1 Hybrid 10/silver 0\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        return (f, w, session.Creature!);
    }

    static int Tagged(Creature c, string label) => c.Effects.Count(e => e.Tag == ForkForms.TagPrefix + label.ToUpperInvariant());

    [DataFact]
    public void AKeepFormChangesLooksAndEffectsAndEverythingGoesWithIt()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        int app = pc.AppearanceType, size = pc.Size;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "hybrid"));
        Assert.Equal("Hybrid", ForkForms.Current(pc));
        Assert.Equal(5, pc.AppearanceType);
        Assert.Equal(4, pc.Size);
        Assert.Equal(5, Tagged(pc, "Hybrid"));                       // Str, Dex, Con, natural armour, damage reduction... and fire
        Assert.Equal("OW_NO_VERBAL", pc.Locals.Strings[ForkForms.CastLocal]);
        Assert.Equal(1, pc.Locals.Ints["OW_NO_VERBAL"]);
        Assert.Equal("regen", pc.Locals.Strings[ForkForms.SpecialsLocal]);
        Assert.Equal(ForkForms.AlreadyIn, ForkForms.Shift(w, pc, "Hybrid"));
        Assert.Equal(ForkForms.NoSuchForm, ForkForms.Shift(w, pc, "Nothing"));

        // from one form to another: the first goes whole
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Beast"));
        Assert.Equal(0, Tagged(pc, "Hybrid"));
        Assert.False(pc.Locals.Strings.ContainsKey(ForkForms.CastLocal));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NO_VERBAL"));
        Assert.Equal(6, pc.AppearanceType);
        Assert.Equal(3, Tagged(pc, "Beast"));

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.Equal("", ForkForms.Current(pc));
        Assert.Equal(0, Tagged(pc, "Beast"));
        Assert.Equal(app, pc.AppearanceType);
        Assert.Equal(size, pc.Size);
    }

    [DataFact]
    public void ACreatureThatDiesInAFormIsInItsOwnShapeAgain()
    {
        // Request 470 item 4 (book: "When killed, a shapechanged creature reverts to its natural form"): keep and poly forms.
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Beast"));
        OpenWinter.Game.Rules.HitPoints.Die(w, pc, 0);
        Assert.True(pc.IsDead);
        Assert.Equal("", ForkForms.Current(pc));
        Assert.Equal(0, Tagged(pc, "Beast"));
        var (g, w2, other) = Setup(); using var gx = g;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w2, other, "Wolfpoly"));
        OpenWinter.Game.Rules.HitPoints.Die(w2, other, 0);
        Assert.Equal("", ForkForms.Current(other));
    }

    [DataFact]
    public void ACastSpellTakesTheFormAndTheNextOneChangesBack()
    {
        // Request 470 item 4: fork_form Spell (a yuan-ti's alternate form is a spell-like ability, at will).
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("formspell");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkForms.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes("2DA V2.0" + "\n" + "\n" + "  Label Mode Poly Appearance Size Spell" + "\n" + "0 Viper keep **** 6 2 77" + "\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        Assert.Equal(ForkForms.NotApplicable, ForkForms.BySpell(w, pc, 5));
        Assert.Equal(ForkForms.Done, ForkForms.BySpell(w, pc, 77));
        Assert.Equal("Viper", ForkForms.Current(pc));
        Assert.Equal(2, pc.Size);
        Assert.Equal(ForkForms.Done, ForkForms.BySpell(w, pc, 77));
        Assert.Equal("", ForkForms.Current(pc));
    }

    [DataFact]
    public void ASpecialThatIsTextIsACreatureStringAndAGrowingFormRuinsPlainGearButNotMagic()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        foreach (var worn in pc.Equipment.Values.ToArray()) w.Inventory.Unequip(pc, worn);
        var shirt = w.Inventory.CreateOn("nw_cloth001", pc, 1, "SHIRT")!;
        Assert.True(w.Inventory.Equip(pc, shirt, EquipSlot.Index(EquipSlot.Chest)));
        pc.Size = 3;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Bigcat"));
        Assert.Equal("1d8", pc.Locals.Strings["OW_RAKE"]);
        Assert.Equal(1, pc.Locals.Ints["OW_TRIP_BITE"]);
        Assert.False(pc.Locals.Strings.ContainsKey("OW_X"));
        Assert.True(shirt.IsDestroyed);
        Assert.Equal(1, pc.Locals.Ints[ForkForms.RuinedLocal]);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.False(pc.Locals.Strings.ContainsKey("OW_RAKE"));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_TRIP_BITE"));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkForms.RuinedLocal));

        var coat = w.Inventory.CreateOn("nw_cloth001", pc, 1, "COAT")!;
        coat.Properties.Add(new ItemProperty { Type = 1, CostTableValue = 1 });
        Assert.True(w.Inventory.Equip(pc, coat, EquipSlot.Index(EquipSlot.Chest)));
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Bigcat"));
        Assert.False(coat.IsDestroyed);                                                      // magic shifts to fit
        ForkForms.Shift(w, pc, "");
        w.Module.Locals.Ints[World.PnpOff2Variable] = 1 << (int)PnpRule.FormGearRuin - 32;
        var vest = w.Inventory.CreateOn("nw_cloth001", pc, 1, "VEST")!;
        w.Inventory.Unequip(pc, coat);
        Assert.True(w.Inventory.Equip(pc, vest, EquipSlot.Index(EquipSlot.Chest)));
        ForkForms.Shift(w, pc, "Bigcat");
        Assert.False(vest.IsDestroyed);                                                      // the rule is left out
    }

    /// <summary>Gear drop_worn (a snake has no body to wear anything on): everything worn (body, head, arms, feet, back, hands, rings, amulet, belt, ammunition) falls to the ground, magic or not (MM glossary, Alternate Form); plot items stay.</summary>
    [DataFact]
    public void AFormWithNothingToWearItOnDropsTheGearToTheGround()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        foreach (var worn in pc.Equipment.Values.ToArray()) w.Inventory.Unequip(pc, worn);
        var coat = w.Inventory.CreateOn("nw_cloth001", pc, 1, "COAT")!;
        coat.Properties.Add(new ItemProperty { Type = 1, CostTableValue = 1 });
        Assert.True(w.Inventory.Equip(pc, coat, EquipSlot.Index(EquipSlot.Chest)));
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Snake"));
        Assert.False(pc.Equipment.ContainsValue(coat));
        Assert.False(coat.IsDestroyed);                                                        // dropped, not ruined
        Assert.Equal(pc.Area, coat.Area);
        Assert.Equal(1, pc.Locals.Ints[ForkForms.DroppedLocal]);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        var ring = w.Inventory.CreateOn("nw_it_mring001", pc, 1, "RING")!;
        Assert.True(w.Inventory.Equip(pc, ring, EquipSlot.Index(EquipSlot.LeftRing)));
        var belt = w.Inventory.CreateOn("nw_it_mbelt001", pc, 1, "BELT")!;
        w.Inventory.Equip(pc, belt, EquipSlot.Index(EquipSlot.Belt));
        pc.Equipment[EquipSlot.Belt] = belt;                                                    // whatever the belt asks of its wearer
        var amulet = w.Inventory.CreateOn("nw_it_mneck001", pc, 1, "AMULET")!;
        Assert.True(w.Inventory.Equip(pc, amulet, EquipSlot.Index(EquipSlot.Neck)));
        ForkForms.Shift(w, pc, "Snake");
        Assert.False(pc.Equipment.ContainsValue(ring));                                        // a snake has no fingers
        Assert.False(pc.Equipment.ContainsValue(belt));                                        // and no waist
        Assert.Equal(pc.Area, ring.Area);
        Assert.Equal(pc.Area, belt.Area);
        Assert.True(pc.Equipment.ContainsValue(amulet));                                       // an amulet hangs round a neck
        ForkForms.Shift(w, pc, "");
        w.Inventory.Unequip(pc, amulet);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkForms.DroppedLocal));
        Assert.False(pc.Equipment.ContainsValue(coat));                                        // changing back does not pick it up

        var shirt = w.Inventory.CreateOn("nw_cloth001", pc, 1, "SHIRT")!;
        shirt.Plot = true;
        Assert.True(w.Inventory.Equip(pc, shirt, EquipSlot.Index(EquipSlot.Chest)));
        ForkForms.Shift(w, pc, "Snake");
        Assert.True(pc.Equipment.ContainsValue(shirt));                                        // plot stays
        ForkForms.Shift(w, pc, "");

        w.Module.Locals.Ints[World.PnpOff2Variable] = 1 << (int)PnpRule.FormGearRuin - 32;
        var vest = w.Inventory.CreateOn("nw_cloth001", pc, 1, "VEST")!;
        w.Inventory.Unequip(pc, shirt);
        Assert.True(w.Inventory.Equip(pc, vest, EquipSlot.Index(EquipSlot.Chest)));
        ForkForms.Shift(w, pc, "Snake");
        Assert.True(pc.Equipment.ContainsValue(vest));                                         // the rule is left out
    }

    [DataFact]
    public void APolyFormIsAPolymorphThatEndsWithTheForm()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Wolfpoly"));
        Assert.NotNull(pc.PolymorphForm);
        Assert.Equal(1, Tagged(pc, "Wolfpoly"));
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.Equal(0, Tagged(pc, "Wolfpoly"));
    }

    [DataFact]
    public void ReturningFromAPolyFormChangesBackAtOnceAndLeavesBodyPartsToScripts()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        int human = pc.AppearanceType;
        pc.BodyParts[0] = 1;
        ForkForms.Shift(w, pc, "Hybrid");
        pc.BodyParts[0] = 192;                                    // a script gives the hybrid its wolf head
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Wolfpoly"));
        Assert.NotNull(pc.PolymorphForm);
        Assert.Equal(human, pc.PolymorphForm!.OldAppearance);     // the hybrid's looks were put back before the poly took the snapshot
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.Null(pc.PolymorphForm);                            // synchronous, no 0.5 s wait
        Assert.Equal(human, pc.AppearanceType);
        Assert.Equal(192, pc.BodyParts[0]);                       // the restore did not touch the body parts
        pc.BodyParts[0] = 1;                                      // what the script sets right after the return
        for (int i = 0; i < 30; i++) w.Step(0.1f);
        Assert.Equal(1, pc.BodyParts[0]);                         // and nothing later overwrites it
        Assert.Equal(human, pc.AppearanceType);
    }

    [DataFact]
    public void AScriptCanSkipAFormChange()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        // the event is sent only to a listening script; without one the shift goes through, and its events carry FORM and FROM
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Hybrid"));
        Assert.Equal("Hybrid", pc.Locals.Strings[ForkForms.FormLocal]);
    }

    [DataFact]
    public void ARestEndsAFormUnlessItStaysAndAFormThatStaysIsNotUndoneByIt()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        ForkForms.Shift(w, pc, "Beast");
        CreatureRules.Rest(w, pc);
        Assert.Equal("", ForkForms.Current(pc));
        Assert.Equal(0, Tagged(pc, "Beast"));

        ForkForms.Shift(w, pc, "Hybrid");
        CreatureRules.Rest(w, pc);
        Assert.Equal("Hybrid", ForkForms.Current(pc));
        Assert.Equal(5, Tagged(pc, "Hybrid"));

        ForkForms.Shift(w, pc, "Wolfpoly");
        CreatureRules.Rest(w, pc);
        Assert.Equal("", ForkForms.Current(pc));
        Assert.Equal(0, Tagged(pc, "Wolfpoly"));
    }

    [DataFact]
    public void APolyFormAddsToTheOwnScoresAndItsSpecialsAreIntsWhileItLasts()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Bearpoly"));
        Assert.Equal(1, pc.Locals.Ints[CreatureRules.FormAddLocal]);
        Assert.Equal(16, pc.Locals.Ints["OW_FORM_STR"]);
        Assert.Equal(8, pc.Locals.Ints["OW_FORM_CON"]);
        Assert.Equal(1, pc.Locals.Ints["OW_GRAB"]);
        Assert.Equal(1, pc.Locals.Ints["OW_POUNCE"]);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.False(pc.Locals.Ints.ContainsKey(CreatureRules.FormAddLocal));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_FORM_STR"));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_GRAB"));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_POUNCE"));
    }

    [DataFact]
    public void ATemplateNamesTheFormsAndOverridesTheirReductionAndControl()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Lycan"));
        Assert.Equal(new[] { "Hybrid" }, ForkTemplates.FormsOf(w, pc));
        Assert.Equal(ForkForms.NotAllowed, ForkForms.Shift(w, pc, "Beast"));                       // the template doesn't list it
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Hybrid"));
        var k = EffectConstants.Of(w);
        var dr = pc.Effects.Single(e => e.Tag == ForkForms.TagPrefix + "HYBRID" && e.Type == k["EFFECT_TYPE_DAMAGE_REDUCTION"]);
        Assert.Equal(10, dr.Ints[0]);                                                              // the template's 10, not the form's 5
        Assert.Equal("0", pc.Locals.Strings[ForkForms.ControlLocal]);
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Lycan"));
        Assert.Null(ForkTemplates.FormsOf(w, pc));
    }

    /// <summary>Request 446: a true dragon's Change Shape: it keeps its scores and hit points, and loses claws, breath, flight and speed.</summary>
    [DataFact]
    public void ADragonInManShapeKeepsItsScoresAndLosesWhatItCannotUse()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("forms446");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkForms.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Label Mode Appearance Size Speed Specials Cast", "0 Man keep 6 3 75 OW_NO_NATURAL;OW_NO_BREATH;OW_NO_FLY;OW_ICE_WALK ****", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Locals.Ints[OpenWinter.Game.Rules.CreatureRules.FlyLocal] = 100;
        Assert.True(OpenWinter.Game.Rules.CreatureRules.IsFlying(pc));
        int str = pc.Abilities[0], hp = pc.MaxHitPoints;
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Man"));
        Assert.Equal(6, pc.AppearanceType);
        Assert.Equal(str, pc.Abilities[0]);
        Assert.Equal(hp, pc.MaxHitPoints);
        Assert.False(OpenWinter.Game.Rules.CreatureRules.IsFlying(pc));
        Assert.Equal(OpenWinter.Game.Combat.CombatSystem.BreathCannot, w.System<OpenWinter.Game.Combat.CombatSystem>().Breath(pc, "any"));
        Assert.Equal(1, pc.Locals.Ints[OpenWinter.Game.Rules.ForkIceBalance.WalkLocal]);                  // icewalking rides on the same Specials
        Assert.Equal(1, Tagged(pc, "Man"));                                     // the slower pace
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.True(OpenWinter.Game.Rules.CreatureRules.IsFlying(pc));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NO_FLY"));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_ICE_WALK"));
    }

    [DataFact]
    public void AShapechangeTakesOnlyTheLooksAndTheSmallerPlantsComeFromATable()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("plants455");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkShapechange.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Appearance Name MaxHD", "0 6 Treant 4", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        int app = pc.AppearanceType, size = pc.Size, hp = pc.MaxHitPoints, str = pc.Abilities[0];
        Assert.Equal(ForkShapechange.Result.NotAllowed, ForkShapechange.Take(w, pc, 7, "", plantsOnly: true));   // not in the plant table
        Assert.Equal(ForkShapechange.Result.NoSuchForm, ForkShapechange.Take(w, pc, 0, "no_such_blueprint"));
        Assert.Equal(ForkShapechange.Result.Done, ForkShapechange.Take(w, pc, 6, "", plantsOnly: true));
        Assert.Equal(6, pc.AppearanceType);
        Assert.Equal((hp, str), (pc.MaxHitPoints, pc.Abilities[0]));                                          // only the looks changed
        Assert.True(ForkShapechange.Is(pc));
        Assert.Equal(ForkShapechange.Result.AlreadyIn, ForkShapechange.Take(w, pc, 6, ""));
        Assert.True(ForkShapechange.End(w, pc));
        Assert.Equal((app, size), (pc.AppearanceType, pc.Size));
        Assert.False(ForkShapechange.End(w, pc));
        Assert.Equal(ForkShapechange.Result.Done, ForkShapechange.Take(w, pc, 0, "nw_goblina", maxHd: 20, seconds: 6));   // a blueprint's looks, for six seconds
    }

    [DataFact]
    public void AFormUntilDawnSurvivesARestAndEndsWhenTheMorningComes()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("dawn363");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkForms.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Label Mode Appearance Size Rest", "0 Night keep 6 **** dawn", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        w.Clock.Set(22, 0, 0, 0);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Night"));
        CreatureRules.Rest(w, pc);
        Assert.Equal("Night", ForkForms.Current(pc));                                  // a rest does not end it
        Assert.True(pc.Locals.Floats.ContainsKey(ForkForms.DawnLocal));
        double hoursToDawn = 8;                                                         // 22:00 to the 6 o'clock dawn
        Assert.True(pc.Locals.Floats[ForkForms.DawnLocal] - w.GameTime is var left && Math.Abs(left - hoursToDawn * w.Clock.HourMs / 1000.0) < 1.0);
    }

    [DataFact]
    public void AKeepFormMaySetTheBodysScoresOutright()                              // request 683
    {
        var (f, w, pc) = Setup(); using var fx = f;
        ForkBeholderTests.Table(w, ForkForms.Table, "  Label Mode SetStr SetDex SetCon\n0 Viper keep 4 17 11\n");
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr), wis = CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis);
        int max = CreatureRules.MaxHitPoints(w, pc);
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Viper"));
        Assert.Equal(4, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.Equal(17, CreatureRules.BaseAbility(w, pc, NwRules.AbilityDex));
        Assert.Equal(11, CreatureRules.BaseAbility(w, pc, NwRules.AbilityCon));
        Assert.Equal(wis, CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis));
        Assert.Equal(max, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.Equal(str, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
    }
}
