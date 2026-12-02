using System.Reflection;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>LevelChoice.Copy, what Recommend completes (request 269: a pick it dropped was planned as never made).</summary>
public class ForkLevelChoiceTests
{
    [Fact]
    public void ACopyCarriesEveryPickInCollectionsOfItsOwn()
    {
        var p = new LevelChoice
        {
            Class = 1, CastAdvance = 9, CastAdvanceDivine = 2, ExtraSlotClass = 3, PnpFamiliars = true,
            SpellSwapForget = 4, SpellSwapLearn = 5, ManeuverSwapForget = 6, ManeuverSwapLearn = 7,
        };
        p.Skills[1] = 2; p.Feats.Add(3); p.Spells[1] = new() { 4 }; p.Barred.Add(5); p.Languages.Add(6);
        p.ExtraSpells.Add(new() { 7 }); p.ExtraSlots.Add(8);
        var c = p.Copy();
        foreach (var field in typeof(LevelChoice).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            Assert.Equivalent(field.GetValue(p), field.GetValue(c), strict: true);
            if (!field.FieldType.IsValueType && field.FieldType != typeof(string)) Assert.NotSame(field.GetValue(p), field.GetValue(c));
        }
        Assert.NotSame(p.Spells[1], c.Spells[1]);
        Assert.NotSame(p.ExtraSpells[0], c.ExtraSpells[0]);
    }
}
