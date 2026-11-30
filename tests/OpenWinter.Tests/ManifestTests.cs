using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Manifesting a power with the fork's own psionics: it goes through the ordinary cast, costs power points instead of
/// a slot, runs the power's own script at the manifester level, and has no spell components. The stock Mage Armor
/// script stands in for a power's script.
/// </summary>
public class ManifestTests
{
    const int Psion = 4, MageArmor = 102, NoScript = 2;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork manifest");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book   Powers   Ability\n0 {Psion}     t_book t_powers INT\n");
        Table("t_book", "  Level PowersKnown MaxPowerLevel PowerPoints\n0 1 3 1 2\n1 2 5 1 6\n2 3 7 2 11\n3 4 9 2 17\n4 5 11 3 25\n");
        Table("t_powers", $"  Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n1 other 1 101 {NoScript}\n");
        Table("fork_powers", $"  Spell Script        Augment\n0 {MageArmor}   nw_s0_magearm 2\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Race = 6;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Psion, Level = level });
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].KnownSpells[1].AddRange(new[] { MageArmor, NoScript });
        pc.Actions.Clear();
        return (f, w, pc);
    }

    static void Manifest(ModuleTransitionTests.Fixture f, Creature pc, int meta = NwRules.MetaNone)
    {
        pc.Actions.Add(new CastSpellAction { Spell = MageArmor, Class = Psion, MetaMagic = meta, Target = pc.Id });
        for (int i = 0; i < (int)(7f * GameServer.TickRate); i++) f.Server.Tick(1f / GameServer.TickRate);
    }

    static Effect? Armor(Creature pc) => pc.Effects.FirstOrDefault(e => e.SpellId == MageArmor);

    [DataFact]
    public void AManifestedPowerRunsItsScriptAtTheManifesterLevelAndCostsPoints()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        int points = ForkPsionics.PointsLeft(w, pc);
        Manifest(f, pc);
        Assert.NotNull(Armor(pc));
        Assert.Equal(5, Armor(pc)!.CasterLevel);
        Assert.Equal(points - 1, ForkPsionics.PointsLeft(w, pc));   // a 1st-level power: 1 point
    }

    [DataFact]
    public void AugmentingSpendsWholeStepsAndNeverMoreThanTheManifesterLevel()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        ForkPsionics.SetAugment(pc, 3);                              // steps of 2: only 2 are used
        var slot = SpellSlots.Find(w, pc, MageArmor, SpellSlots.MetaAny, Psion, 0, false, anyMetaInClass: true)!;
        Assert.Equal((SlotKind.Power, 3, 2), (slot.Kind, slot.Points, slot.Augment));
        ForkPsionics.SetAugment(pc, 99);
        slot = SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Psion, 0, false)!;
        Assert.Equal((5, 4), (slot.Points, slot.Augment));           // manifester level 5 caps the whole cost
        int points = ForkPsionics.PointsLeft(w, pc);
        Manifest(f, pc);
        Assert.Equal(points - 5, ForkPsionics.PointsLeft(w, pc));
        Assert.Equal(4, pc.Locals.Ints.GetValueOrDefault("OW_PSI_AUGMENT_USED"));
        Assert.Equal(5, pc.Locals.Ints.GetValueOrDefault("OW_PSI_ML"));
    }

    [DataFact]
    public void WithoutThePointsNothingHappens()
    {
        var (f, w, pc) = Setup(1); using var _ = f;
        Assert.True(ForkPsionics.Spend(w, pc, ForkPsionics.PointsLeft(w, pc)));
        Manifest(f, pc);
        Assert.Null(Armor(pc));
        Assert.Equal(0, ForkPsionics.PointsLeft(w, pc));
    }

    [DataFact]
    public void SilenceDoesNotStopAPower()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_SILENCE"], SubType = k.Magical }, k.Temporary, pc, 60f);
        Manifest(f, pc);
        Assert.NotNull(Armor(pc));
    }

    [DataFact]
    public void MetamagicAPowerWithNoScriptAndTheClassicRulesAreRefused()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        Assert.Null(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaExtend, Psion, 0, false));
        Assert.Null(SpellSlots.Find(w, pc, NoScript, NwRules.MetaNone, Psion, 0, false));
        Assert.NotNull(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Psion, 0, false));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Null(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, Psion, 0, false));
    }

    [DataFact]
    public void TheSpellbookListsThePowersWithThePoints()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        ForkPsionics.SetAugment(pc, 4);
        var book = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.SpellbookRequests.Describe(w, pc)));
        var mind = book.RootElement.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("class").GetInt32() == Psion);
        Assert.Equal(5, mind.GetProperty("casterLevel").GetInt32());
        var psionic = mind.GetProperty("psionic");
        Assert.Equal((25 + 10, 25 + 10, 4), (psionic.GetProperty("points").GetInt32(), psionic.GetProperty("maxPoints").GetInt32(), psionic.GetProperty("augment").GetInt32()));
        var first = mind.GetProperty("levels").EnumerateArray().Single(l => l.GetProperty("level").GetInt32() == 1).GetProperty("spells").EnumerateArray().ToList();
        Assert.True(first.Single(e => e.GetProperty("spell").GetInt32() == MageArmor).GetProperty("ready").GetInt32() > 0);
        Assert.Equal(0, first.Single(e => e.GetProperty("spell").GetInt32() == NoScript).GetProperty("ready").GetInt32());
    }

    [DataFact]
    public void TheSaveDifficultyUsesTheManifestingAbility()
    {
        var (f, w, pc) = Setup(5); using var _ = f;
        var info = new SpellCastInfo { SpellId = MageArmor, ClassType = Psion, SpellLevel = 1 };
        info.SaveDC = -1;
        pc.LastSpell = info;
        Assert.Equal(10 + 1 + CreatureRules.Modifier(CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt)), CreatureRules.SpellSaveDC(w, pc));
    }
}
