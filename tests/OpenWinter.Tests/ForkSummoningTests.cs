using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The thaumaturgist's conjuring: Augment Summoning, Extended Summoning and the "able to cast" requirement.</summary>
public class ForkSummoningTests
{
    const int Wizard = 10, Shadowdancer = 27, Summon1 = 174, Fireball = 58, MageArmor = 102;

    static (ModuleTransitionTests.Fixture F, Creature Pc, OpenWinter.Game.World W) Setup(params int[] feats)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Thaum");
        var w = f.Server.World;
        var rows = new StringBuilder("2DA V2.0\n\n   Descriptor Subschool\n");
        for (int i = 0; i <= Summon1; i++) rows.Append($"{i} **** {(i == Summon1 ? "0x1000" : i == MageArmor ? "0x8" : "****")}\n");
        var source = new MemorySource("thaumaturgist");
        source.Set(ResKey.Of("prc_spells", ResType.TwoDA), Encoding.ASCII.GetBytes(rows.ToString()));
        source.Set(ResKey.Of(w.Resources.TwoDA("classes").Get(Shadowdancer, "PreReqTable").ToLowerInvariant(), ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\n\n LABEL ReqType ReqParam1 ReqParam2\n0 A SPELLOR {Summon1} ****\n1 B SPELLOR {Fireball} ****\n2 C SPELLOR {Fireball} ****\n"));
        w.Resources.AddFirst(source);
        var pc = session.Creature!;
        pc.Feats.AddRange(feats);
        return (f, pc, w);
    }

    static Creature Call(OpenWinter.Game.World w, Creature pc, int spell)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.SummonCreature, SubType = k.Magical, Creator = pc.Id, SpellId = spell };
        e.Strings[0] = "nw_goblina";
        e.Ints[0] = -1;
        w.System<EffectSystem>().ApplyAtLocation(e, k.Temporary, pc.Location, 60);
        w.Step(0.1f);
        return Assert.IsType<Creature>(w.Get(pc.Effects.Last(x => x.Type == k.SummonCreature).SummonedObject));
    }

    [DataFact]
    public void AugmentSummoningStrengthensWhatASummoningSpellCalls()
    {
        var (fx, pc, w) = Setup(ForkSummoning.FeatAugment); using var _ = fx;
        var plain = w.Creatures.FromBlueprint("nw_goblina")!;
        int Str(Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityStr);
        int Con(Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityCon);
        var summoned = Call(w, pc, Summon1);
        Assert.Equal((Str(plain) + 4, Con(plain) + 4), (Str(summoned), Con(summoned)));
        Assert.Equal(1, summoned.Locals.Ints["Augmented"]);                                    // PRC's scripts leave it alone
        Assert.Equal(Str(plain), Str(Call(w, pc, MageArmor)));                                 // another subschool
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(Str(plain), Str(Call(w, pc, Summon1)));                                   // its scripts do it there
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        pc.Feats.Remove(ForkSummoning.FeatAugment);
        Assert.Equal(Str(plain), Str(Call(w, pc, Summon1)));
    }

    [DataFact]
    public void ExtendedSummoningDoublesAndAddsUpWithExtendSpell()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        var cast = new SpellCastInfo { SpellId = Summon1, CasterLevel = 5, ClassType = Wizard };
        float Of(SpellCastInfo i, int meta) => ForkSummoning.Stretch(w, pc, i, meta);
        Assert.Equal((1f, 1f), (Of(cast, 0), Of(cast, 2)));                                    // the script extends that one itself
        pc.Feats.Add(ForkSummoning.FeatExtended);
        Assert.Equal((2f, 1.5f), (Of(cast, 0), Of(cast, 2)));                                  // 2 x 1.5 = 3 times in all
        Assert.Equal(3f, Of(cast, 2 | 4));                                                     // Maximize hides Extend from the script
        Assert.Equal(1f, Of(new SpellCastInfo { SpellId = MageArmor, ClassType = Wizard }, 0));
        Assert.Equal(1f, Of(new SpellCastInfo { SpellId = Summon1, CastItem = 5 }, 0));        // a scroll isn't his own casting
    }

    [DataFact]
    public void AClassCanAskForOneOfSeveralSpells()
    {
        var (fx, pc, w) = Setup(); using var _ = fx;
        pc.Classes.Clear();
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 18;
        var wizard = new CreatureClass { Class = Wizard, Level = 5 };
        pc.Classes.Add(wizard);
        string[] Errors() => ProgressionRules.PrerequisiteErrors(w, pc, Shadowdancer).Select(e => e.Message).ToArray();
        string text = Assert.Single(Errors());
        Assert.StartsWith("Requires the ability to cast ", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, " or "));             // the same name only once
        wizard.KnownSpells[4].Add(Fireball);
        Assert.Single(Errors());                                                               // no fourth-level slots yet
        wizard.KnownSpells[3].Add(Fireball);
        Assert.Empty(Errors());
        pc.Classes[0] = new CreatureClass { Class = 4, Level = 5 };
        Assert.Single(Errors());
    }
}
