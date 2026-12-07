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
    public void AnAuraNearbyCanDisruptACastAndOnlyByTheBook()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var singer = f.Join("Mind").Session.Creature!;
        singer.Position = pc.Position + new System.Numerics.Vector3(3, 0, 0);
        Assert.True(ForkInterference.Add(singer, new ForkInterference.Aura { Tag = "voice", Feet = 30, Dc = 200, AddLevel = true }));
        bool Lands()
        {
            Sorc(w, pc);
            Run(f, 7f);
            pc.Effects.RemoveAll(e => e.SpellId == MageArmor);
            pc.Actions.Clear(); Cast(w, pc, 0); Run(f, 7f);
            return pc.Effects.Any(e => e.SpellId == MageArmor);
        }
        Assert.False(Lands());
        Assert.Equal(new[] { "voice" }, ForkInterference.Tags(singer));

        singer.Position = pc.Position + new System.Numerics.Vector3(20, 0, 0);    // beyond 30 feet
        Assert.True(Lands());
        singer.Position = pc.Position + new System.Numerics.Vector3(3, 0, 0);
        Classic(w);
        Assert.True(Lands());
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.True(ForkInterference.Remove(singer, ""));
        Assert.True(Lands());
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

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void HasteLetsASecondSpellGoOffInTheRoundOnlyUnderTheClassicRules(bool classic)
    {
        var (f, w, pc) = Setup(); using var _ = f;
        if (classic) Classic(w);
        Wiz(w, pc, 0, 0);
        pc.Effects.Add(new Effect { Type = NwRules.EffectHaste, DurationType = 2 });
        Assert.Equal(classic, CastSpellAction.HasteSpeedsCasting(w));
        Cast(w, pc, 0); Cast(w, pc, 0);
        Run(f, 5.5f);
        Assert.Equal(classic, pc.Actions.Count == 0);
        Run(f, 4f);
        Assert.Empty(pc.Actions);
    }

    [DataFact]
    public void TheHasteSwitchStopsTheDoubleCastUnderTheClassicRulesToo()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Classic(w);
        Assert.True(CastSpellAction.HasteSpeedsCasting(w));
        OpenWinter.Game.Combat.RulesToggles.HasteNoDoubleCast = true;
        try { Assert.False(CastSpellAction.HasteSpeedsCasting(w)); }
        finally { OpenWinter.Game.Combat.RulesToggles.HasteNoDoubleCast = false; }
        Assert.True(CastSpellAction.HasteSpeedsCasting(w));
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

    [DataFact]
    public void ACastKeepsTheFurtherTargetsTheCasterPickedByTheBook()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var other = f.Join("Mind").Session.Creature!;
        uint[]? Kept(List<uint>? extra, bool queued = false)
        {
            if (queued) { ForkCastTargets.Queue(pc, other.Id); ForkCastTargets.Queue(pc, 999999); }
            int before = w.System<ForkCasts>().Last;
            pc.Actions.Clear();
            pc.Actions.Add(new CastSpellAction { Spell = MageArmor, Cheat = true, Instant = true, Target = pc.Id, ExtraTargets = extra });
            Run(f, 3f);
            Assert.True(w.System<ForkCasts>().Last > before);
            return w.System<ForkCasts>().Find(w.System<ForkCasts>().Last)!.Targets;
        }
        Assert.Equal(new[] { other.Id }, Kept([other.Id, 999999]));     // what is not there is dropped
        Assert.Empty(Kept([]));                                          // an empty list: every further one hits the first
        Assert.Null(Kept(null));                                         // no list: the script picks as before
        Assert.Equal(new[] { other.Id }, Kept(null, queued: true));      // a script named them before the cast
        Assert.False(pc.Locals.Strings.ContainsKey(ForkCastTargets.LocalNext));
        Classic(w);
        Assert.Null(Kept([other.Id]));
    }

    [DataFact]
    public void AGrapplingCasterCannotCastAnythingLongerThanAStandardAction()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("long141");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkCastTimes.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes($"2DA V2.0\n\n  Spell Feat Seconds Skip Local\n0 {MageArmor} **** 60 0 ****\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Skills[1] = 60;
        Assert.Null(ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, NwRules.MetaStill, pc.Id));
        pc.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        Assert.Equal("grappledslow", ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, NwRules.MetaStill, pc.Id));   // stilled and sure of the Concentration, but too long: not begun, the spell kept (request 144)
    }

    /// <summary>Request 144: a grappled caster can't begin a spell longer than a standard action; the spell is kept, as the book has it (it is not tried and lost).</summary>
    [DataFact]
    public void AGrapplingCasterWhoAsksForALongSpellKeepsTheSpell()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var src = new OpenWinter.Game.Persistence.MemorySource("long144");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkCastTimes.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes($"2DA V2.0\n\n  Spell Feat Seconds Skip Local\n0 {MageArmor} **** 60 0 ****\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Skills[1] = 60;
        Wiz(w, pc, NwRules.MetaStill);
        pc.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        int before = Ready(pc, NwRules.MetaStill);
        Assert.True(before > 0);
        Cast(w, pc, NwRules.MetaStill); Run(f, 8f);
        Assert.Equal(before, Ready(pc, NwRules.MetaStill));                       // kept
        Assert.False(pc.Effects.Any(e => e.SpellId == MageArmor));                // and not cast
    }

    [DataFact]
    public void TheEngineAsksTheBooksPreCastChecksItself()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.True(SpellTable.Somatic(w, MageArmor));
        bool Lands(int meta, out int left)
        {
            Wiz(w, pc, meta);
            pc.Effects.RemoveAll(e => e.SpellId == MageArmor);
            pc.Actions.Clear(); Cast(w, pc, meta); Run(f, 8f);
            left = Ready(pc, meta);
            return pc.Effects.Any(e => e.SpellId == MageArmor);
        }

        // grappling: a somatic spell can't be cast unless stilled, and a stilled one needs Concentration DC 20 + level
        pc.Locals.Ints[GrappleSystem.PrcLocal] = 1;
        Assert.True(ForkPreCast.Grappling(w, pc));
        Assert.False(Lands(0, out int left)); Assert.Equal(0, left);
        pc.Skills[1] = 0; pc.Abilities[NwRules.AbilityCon] = 1;
        Assert.False(Lands(NwRules.MetaStill, out left));
        pc.Skills[1] = 60;
        Assert.True(Lands(NwRules.MetaStill, out left));
        w.Module.Locals.Ints[ForkPreCast.OffLocal] = 1;                // a module that keeps PRC's checks
        Assert.True(Lands(0, out left));
        w.Module.Locals.Ints.Remove(ForkPreCast.OffLocal);
        Classic(w);
        Assert.True(Lands(0, out left));
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        pc.Locals.Ints.Remove(GrappleSystem.PrcLocal);

        // costly components: without the gold the spell isn't cast and the slot is kept; cast, it is paid
        var src = new OpenWinter.Game.Persistence.MemorySource("precast");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(SpellTable.ComponentTable, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes($"2DA V2.0\n\n  Spell Gold XP\n0 {MageArmor} 100 0\n"));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        pc.Gold = 50;
        Assert.False(Lands(0, out left)); Assert.Equal(1, left);
        Assert.Equal(50, pc.Gold);
        pc.Gold = 250;
        Assert.True(Lands(0, out left));
        Assert.Equal(150, pc.Gold);
    }

    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNextDamagingSpellHitsEachTargetOnceHarderAndAFoeSpellPenetrates(bool classic)
    {
        var (f, w, pc) = Setup(); using var _ = f;
        if (classic) Classic(w);
        var spells = w.System<SpellSystem>();
        var a = w.Creatures.FromBlueprint("nw_goblina")!;
        var b = w.Creatures.FromBlueprint("nw_goblina")!; w.AddToArea(a, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0); w.AddToArea(b, pc.Area!, pc.Position + new System.Numerics.Vector3(0, 2, 0), 0);
        int Hit(GameObject t, int spell) => spells.AdjustDamage(Fire(w, pc, spell, 30), t).Ints[0];

        // Smiting Spell: the first damaging spell takes it, once on each target; the next spell has none.
        ForkNextSpellDamage.Arm(w, pc, 7, 0);
        Assert.Equal(30, spells.AdjustDamage(Fire(w, pc, -1, 30), a).Ints[0]);   // damage without a spell keeps it
        Assert.Equal(7, ForkNextSpellDamage.Waiting(w, pc));
        Assert.Equal(37, Hit(a, MageArmor));
        Assert.Equal(30, Hit(a, MageArmor));
        Assert.Equal(37, Hit(b, MageArmor));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkNextSpellDamage.Local));
        Assert.Equal(30, Hit(b, 103));
        // Gone after its rounds.
        ForkNextSpellDamage.Arm(w, pc, 5, 1);
        Run(f, 7);
        Assert.Equal(0, ForkNextSpellDamage.Waiting(w, pc));
        Assert.Equal(30, Hit(a, 104));
        // A script may just set the local.
        pc.Locals.Ints[ForkNextSpellDamage.Local] = 3;
        Assert.Equal(33, Hit(a, 105));

        // A foe's SpellPen: a caster level check of 1 + 10 against 14 fails, + 4 beats it; other kinds don't count.
        var source = new OpenWinter.Game.Persistence.MemorySource("fork foe spellpen");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_foe", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Feat Group Race Bonus Skills Damage SpellPen\r\n0 27071 exorcist 12 0 **** 0 4\r\n"));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
        a.Race = 12; b.Race = 7;
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeSpellPenBonus(w, pc, a));
        Assert.True(SpellDefense.ResistanceRoll(w, a, pc, 10, 14, false, _ => 0));
        pc.Feats.Add(27071);
        Assert.Equal(4, OpenWinter.Game.Combat.ForkClassRules.FoeSpellPenBonus(w, pc, a));
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeSpellPenBonus(w, pc, b));
        Assert.False(SpellDefense.ResistanceRoll(w, a, pc, 10, 14, false, _ => 0));
        Assert.True(SpellDefense.ResistanceRoll(w, b, pc, 10, 14, false, _ => 0));
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeSkillBonus(w, pc, a, 1));   // a SpellPen row gives no skill bonus

        // 接口 227: a GoodEvil column narrows the foe to evil ones.
        var evil = new OpenWinter.Game.Persistence.MemorySource("fork foe evil");
        evil.Set(OpenWinter.Aurora.Resources.ResKey.Of("fork_foe", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n   Feat Group Race Bonus Skills Damage SpellPen GoodEvil LawChaos\n0 27071 exorcist 12 0 **** 0 4 E ****\n"));
        w.Resources.AddFirst(evil); w.Resources.ClearCaches();
        a.GoodEvil = 50;
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.FoeSpellPenBonus(w, pc, a));
        a.GoodEvil = 10;
        Assert.Equal(4, OpenWinter.Game.Combat.ForkClassRules.FoeSpellPenBonus(w, pc, a));
    }
}
