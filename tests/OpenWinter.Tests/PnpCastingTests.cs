using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Quickened and spontaneous casting by the book (Player's Handbook: Quicken Spell, metamagic and spontaneous
/// casters). The classic rules keep the way the game plays.
/// </summary>
public class PnpCastingTests
{
    const int MageArmor = 102, Wizard = 10, Sorcerer = 9, QuickenFeat = 29, ExtendFeat = 12;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Caster");
        var w = f.Server.World; w.EnableScripts();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 24; pc.Abilities[NwRules.AbilityCha] = 24;
        pc.Feats.Add(QuickenFeat); pc.Feats.Add(ExtendFeat);
        return (f, w, pc);
    }

    static void Classic(World w) => w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
    static void Run(ModuleTransitionTests.Fixture f, float seconds)
    {
        for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++) f.Server.Tick(1f / GameServer.TickRate);
    }

    static void Wiz(World w, Creature pc, params int[] metas)
    {
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = 20 });
        CreatureRules.EnsureInit(w, pc);
        foreach (int m in metas)
            pc.Classes[0].Memorized[1 + CreatureRules.MetaMagicCost(w, pc, m)].Add((MageArmor, m, true));
    }

    static void Sorc(World w, Creature pc)
    {
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 20 });
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        pc.SpellSlotsLeft.Clear();
    }

    static int Ready(Creature pc, int meta) => pc.Classes[0].Memorized.Sum(l => l.Count(m => m.Spell == MageArmor && m.Meta == meta && m.Ready));

    static void Cast(World w, Creature pc, int meta) => pc.Actions.Add(new CastSpellAction { Spell = MageArmor, MetaMagic = meta, Target = pc.Id });

    [DataFact]
    public void ASpontaneousCasterCannotQuickenByTheBook()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Sorc(w, pc);
        Assert.Null(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaQuicken, Sorcerer, 0, false));
        Assert.NotNull(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaExtend, Sorcerer, 0, false));
        Classic(w);
        Assert.NotNull(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaQuicken, Sorcerer, 0, false));
    }

    [DataFact]
    public void OnlyOneQuickenedSpellARound()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Wiz(w, pc, NwRules.MetaQuicken, NwRules.MetaQuicken);
        pc.Actions.Clear();
        Cast(w, pc, NwRules.MetaQuicken); Cast(w, pc, NwRules.MetaQuicken);
        Run(f, 4.5f);
        Assert.Equal(1, Ready(pc, NwRules.MetaQuicken));          // the second waits for the next round
        Run(f, 4f);
        Assert.Equal(0, Ready(pc, NwRules.MetaQuicken));          // and is cast then, not lost
    }

    [DataFact]
    public void TheClassicRulesLetTwoQuickenedSpellsFollowEachOther()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Classic(w);
        Wiz(w, pc, NwRules.MetaQuicken, NwRules.MetaQuicken);
        pc.Actions.Clear();
        Cast(w, pc, NwRules.MetaQuicken); Cast(w, pc, NwRules.MetaQuicken);
        Run(f, 4.5f);
        Assert.Equal(0, Ready(pc, NwRules.MetaQuicken));
    }

    [DataFact]
    public void SpontaneousMetamagicTakesTheWholeRound()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        bool Has() => pc.Effects.Any(e => e.SpellId == MageArmor);
        void One(int meta, float wait)
        {
            Sorc(w, pc); pc.Effects.RemoveAll(e => e.SpellId == MageArmor);
            Run(f, 7f);                                           // a fresh round
            pc.Actions.Clear(); Cast(w, pc, meta); Run(f, wait);
        }
        One(NwRules.MetaNone, 4f);
        Assert.True(Has());                                       // an ordinary spell is out by now
        One(NwRules.MetaExtend, 4f);
        Assert.False(Has());                                      // the metamagic one is still being cast
        Run(f, 3f);
        Assert.True(Has());
        Classic(w);
        One(NwRules.MetaExtend, 4f);
        Assert.True(Has());
    }

    [DataFact]
    public void AFeatCanLetOneMetamagicBeAddedWithoutTheWholeRound()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var source = new OpenWinter.Game.Persistence.MemorySource("fork metaquick");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_metaquick", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes($"2DA V2.0\r\n\r\n  Feat Meta\r\n0 {ExtendFeat} {NwRules.MetaExtend}\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Sorc(w, pc);
        Run(f, 7f);
        pc.Actions.Clear(); Cast(w, pc, NwRules.MetaExtend); Run(f, 4f);
        Assert.Contains(pc.Effects, e => e.SpellId == MageArmor);  // extended, and out as fast as an ordinary spell
    }

    [DataFact]
    public void ABardCannotSilenceABardSpellByTheBook()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Feats.Add(33);                                         // Silent Spell
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassBard, Level = 20 });
        CreatureRules.EnsureInit(w, pc);
        int BardSpell = Enumerable.Range(0, 800).First(s => CreatureRules.SpellLevelForClass(w, NwRules.ClassBard, s) == 1
            && (SpellTable.MetaMagicMask(w, s) & NwRules.MetaSilent) != 0);
        pc.Classes[0].KnownSpells[1].Add(BardSpell);
        pc.SpellSlotsLeft.Clear();
        Assert.NotNull(SpellSlots.Find(w, pc, BardSpell, NwRules.MetaNone, NwRules.ClassBard, 0, false));
        Assert.Null(SpellSlots.Find(w, pc, BardSpell, NwRules.MetaSilent, NwRules.ClassBard, 0, false));
        Classic(w);
        Assert.NotNull(SpellSlots.Find(w, pc, BardSpell, NwRules.MetaSilent, NwRules.ClassBard, 0, false));
    }

    [DataFact]
    public void EmpowerOnTopOfMaximizeAddsHalfOfANormalRollNotHalfTheMaximum()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var spells = w.System<SpellSystem>();
        var k = EffectConstants.Of(w);
        spells.PushContext(pc.Id, MageArmor, empower: true);
        var added = Enumerable.Range(0, 400).Select(i =>
        {
            var hit = new Effect { Type = k.Damage, Creator = pc.Id, SpellId = MageArmor };
            hit.Ints[0] = 30;                                     // 5d6 maximized
            return spells.AdjustDamage(hit, pc).Ints[0] - 30;
        }).ToList();
        Assert.InRange(added.Min(), 2, 15);                       // half of 5..30
        Assert.InRange(added.Max(), 2, 15);
        Assert.InRange(added.Average(), 7.5, 10.0);               // the book's average is 8.75
        Classic(w);
        var classic = new Effect { Type = k.Damage, Creator = pc.Id, SpellId = MageArmor };
        classic.Ints[0] = 30;
        Assert.Equal(45, spells.AdjustDamage(classic, pc).Ints[0]);
    }

    static Effect Fire(World w, Creature by, int spell, int amount)
    {
        var e = new Effect { Type = EffectConstants.Of(w).Damage, Creator = by.Id, SpellId = spell };
        e.Ints[0] = amount; e.Ints[1] = 256;                      // DAMAGE_TYPE_FIRE
        return e;
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePlainSpellCastNextHasNothingOfTheLastOnesMetamagic(bool classic)
    {
        var (f, w, pc) = Setup(); using var _ = f;
        if (classic) Classic(w);
        var spells = w.System<SpellSystem>();
        SpellCastInfo Info(int meta) => new() { SpellId = MageArmor, CasterLevel = 5, MetaMagic = meta, Target = pc.Id, SpellLevel = 1, ClassType = Wizard, TargetLocation = spells.TargetLocationOf(pc) };
        (int Amount, int Type) Hit() => spells.AdjustDamage(Fire(w, pc, MageArmor, 30), pc) is var e ? (e.Ints[0], e.Ints[1]) : default;

        // Empower on top of Maximize: damage that comes a moment later is still empowered, the next cast's is not.
        spells.RunImpact(pc, Info(NwRules.MetaEmpower | NwRules.MetaMaximize));
        Run(f, 1);
        Assert.InRange(Hit().Amount, 31, 45);
        spells.RunImpact(pc, Info(NwRules.MetaMaximize));
        Assert.Equal((30, 256), Hit());

        // Energy Substitution, as the cast sets it up.
        spells.EnergyOverride = 32;                               // DAMAGE_TYPE_COLD
        spells.RunImpact(pc, Info(0));
        spells.EnergyOverride = 0;
        Assert.Equal((30, 32), Hit());
        spells.RunImpact(pc, Info(0));
        Assert.Equal((30, 256), Hit());

        // A creature a chained spell arced to takes half; the plain spell aimed at it next does all its damage.
        spells.ChainSecondary = true; spells.ChainTarget = pc.Id;
        spells.PushContext(pc.Id, MageArmor, empower: false);
        spells.ChainSecondary = false; spells.ChainTarget = 0;
        Assert.InRange(Hit().Amount, 7, 15);
        spells.RunImpact(pc, Info(0));
        Assert.Equal((30, 256), Hit());
    }

    [DataFact]
    public void TheArcsOfAChainedSpellLeaveItsFirstTargetsMetamagicAlone()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var spells = w.System<SpellSystem>();
        spells.EnergyOverride = 32;
        spells.PushContext(pc.Id, MageArmor, empower: false);
        spells.EnergyOverride = 0;
        spells.ChainSecondary = true; spells.ChainTarget = pc.Id + 1;
        spells.PushContext(pc.Id, MageArmor, empower: false);
        spells.ChainSecondary = false; spells.ChainTarget = 0;
        var hit = spells.AdjustDamage(Fire(w, pc, MageArmor, 30), pc);
        Assert.Equal((30, 32), (hit.Ints[0], hit.Ints[1]));
        // Another spell's plain cast does not touch it either.
        spells.PushContext(pc.Id, MageArmor + 1, empower: false);
        Assert.Equal(32, spells.AdjustDamage(Fire(w, pc, MageArmor, 30), pc).Ints[1]);
    }

    [DataFact]
    public void AQuickenedSpellNeverProvokesByTheBookEvenHasted()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.False(CastSpellAction.QuickenedProvokes(w, hasted: true));
        Assert.False(CastSpellAction.QuickenedProvokes(w, hasted: false));
        Classic(w);
        Assert.True(CastSpellAction.QuickenedProvokes(w, hasted: true));     // as in the original game
        Assert.False(CastSpellAction.QuickenedProvokes(w, hasted: false));
    }
}
