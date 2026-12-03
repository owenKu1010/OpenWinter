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
        "3 Bearpoly poly 2 **** **** 16 2 8 **** **** **** **** **** **** OW_GRAB=1;OW_POUNCE=1 **** **** **** ****\n";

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
}
