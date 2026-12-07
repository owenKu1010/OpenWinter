using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// == on effects, item properties and talents, as measured on the original (parity suite effect_equality): the same value,
/// or two never set; talents by what they are.
/// </summary>
public class EngineEqualityTests
{
    [DataFact]
    public void UnsetEffectsAndPropertiesAreEqualAndTalentsCompareByWhatTheyAre()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        w.Scripts!.VM.JitThreshold = -1;
        const string source = """
            void L(string k, int v) { SetLocalInt(GetModule(), k, v + 10); }
            void main()
            {
                effect a = EffectDamage(5, DAMAGE_TYPE_FIRE); effect b = a; effect c = EffectDamage(5, DAMAGE_TYPE_FIRE); effect n1; effect n2;
                L("copy", a == b); L("alike", a == c); L("unset", n1 == n2); L("unset_set", n1 == a);
                L("unset_invalid", GetFirstEffect(OBJECT_INVALID) == n1);
                itemproperty p = ItemPropertyACBonus(1); itemproperty u1; itemproperty u2;
                L("ip_alike", p == ItemPropertyACBonus(1)); L("ip_unset", u1 == u2);
                L("ip_unset_invalid", GetFirstItemProperty(OBJECT_INVALID) == u1);
                talent t1; talent t2;
                L("tal_unset", t1 == t2); L("tal_alike", TalentSpell(SPELL_FIREBALL) == TalentSpell(SPELL_FIREBALL));
                L("tal_differ", TalentSpell(SPELL_FIREBALL) == TalentSpell(SPELL_HASTE));
            }
            """;
        var code = NssCompiler.Compile(source, "eqtest", w.Scripts.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.VM.Run(new NcsProgram("eqtest", code!), w.Module.Id);
        int V(string k) => w.Module.Locals.Ints.GetValueOrDefault(k) - 10;
        Assert.Equal(1, V("copy")); Assert.Equal(0, V("alike")); Assert.Equal(1, V("unset")); Assert.Equal(0, V("unset_set"));
        Assert.Equal(0, V("unset_invalid"));
        Assert.Equal(0, V("ip_alike")); Assert.Equal(1, V("ip_unset")); Assert.Equal(0, V("ip_unset_invalid"));
        Assert.Equal(1, V("tal_unset")); Assert.Equal(1, V("tal_alike")); Assert.Equal(0, V("tal_differ"));
    }
}
