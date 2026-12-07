using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Spell impacts and the state around them: runs a spell's ImpactScript (spells.2da) with OBJECT_SELF =
/// the caster and the spell context filled in (GetSpellId, GetCasterLevel, GetMetaMagicFeat, GetSpellSaveDC,
/// GetSpellTargetObject, GetSpellCastItem ...), hands that context to the areas of effect the spell creates,
/// keeps per-player spell targeting overrides (SetSpellTargetingData), and resolves counterspells.
/// Casting itself (range, animations, slots, interruption) is <see cref="CastSpellAction"/>.
/// </summary>
public sealed partial class SpellSystem : IWorldSystem
{
    readonly World _world;
    readonly Dictionary<(uint Player, int Spell), TargetingData> _targeting = new();

    public readonly record struct TargetingData(int Shape, float SizeX, float SizeY, int Flags);

    public SpellSystem(World world)
    {
        _world = world;
        world.ObjectAdded += OnObjectAdded;
        world.ObjectRemoved += o => { if (o is Creature) foreach (var key in _targeting.Keys.Where(k => k.Player == o.Id).ToList()) _targeting.Remove(key); };
    }

    public int Order => 12;
    public void Step(float dt)
    {
        // Stored spells waiting on a state (Rules.ForkContingency): a look once a second.
        if ((_contingencyLook += dt) >= 1f) { _contingencyLook = 0; Rules.ForkContingency.Poll(_world); Rules.ForkConcentration.Poll(_world); Rules.ForkSongs.Poll(_world); Rules.ForkWards.Poll(_world); Rules.ForkConditions.Poll(_world); Rules.ForkAboleth.Poll(_world, 1f); Rules.ForkAuras.Poll(_world); Combat.KensaiRules.Poll(_world); Rules.ForkFallen.Poll(_world); Progression.ForkChoice.Poll(_world); Rules.ForkPsiImmune.Poll(_world); Rules.ForkVeil.Poll(_world); Players.ForkSeveredPart.Poll(_world); }
    }
    float _contingencyLook;

    /// <summary>
    /// C# event: a spell's EventSpellCastAt reached its target (target, caster id, spell, harmful), once per event, just
    /// before the target's OnSpellCastAt script; GetLastSpellCastAt is already set.
    /// </summary>
    public event Action<GameObject, uint, int, bool>? SpellLanded;

    /// <summary>A spell's EventSpellCastAt reached its target (CommandFunctions).</summary>
    public void Landed(GameObject target, uint caster, int spell, bool harmful)
    {
        Rules.ForkTaggedEffects.Landed(_world, target, spell);
        Rules.ForkConditions.SpellLanded(_world, target, caster, spell, harmful);
        Rules.ForkAboleth.SpellLanded(_world, target, caster, spell);
        Rules.ForkAbolethGlyph.SpellLanded(_world, target, spell);   // 653
        Combat.KensaiRules.SpellLanded(_world, target, caster, spell);
        Rules.ForkFallen.SpellLanded(_world, target, caster, spell);
        if (target is Door) _world.Events.Tried(target, _world.Get(caster), DoorAttempt.Spell, spell);   // 677 C: knock, dispel
        Rules.ForkAfterCast.Landed(_world, target, caster, spell, harmful);   // request 740 (9)
        SpellLanded?.Invoke(target, caster, spell, harmful);
    }

    // ------------------------------------------------------------------ impact

    /// <summary>
    /// Runs the spell's impact script now as <paramref name="caster"/>. The spell becomes the caster's
    /// current spell (<see cref="GameObject.LastSpell"/>); hostile spells end the caster's invisibility and sanctuary.
    /// </summary>
    /// <param name="impactScript">A script to run instead of the spell's own ("****": none).</param>
    /// <summary>The metamagic of the spell whose impact script is running now (0 outside one): Widen doubles the shapes it asks for.</summary>
    public int ImpactMeta;
    /// <summary>The creature or object the spell whose impact script is running came out of (Rules.ForkSpellEmitter); invalid when it is its caster.</summary>
    public uint ImpactEmitter = GameObject.InvalidId;

    /// <summary>How many times an impact script has been run (a count the metamagic checks read).</summary>
    public int ImpactRuns;
    readonly Dictionary<int, int> _runsBySpell = new();
    public int ImpactRunsOf(int spell) => _runsBySpell.GetValueOrDefault(spell);

    void RunImpactOnce(GameObject caster, SpellCastInfo info, Item? item = null, string? impactScript = null)
    {
        // A stored spell that waits on a spell being aimed at its bearer goes off first.
        Rules.ForkContingency.Aimed(_world, caster, info);
        if (Rules.ForkEpicShields.Countered(_world, caster, info.CasterLevel)) return;   // a readied Epic Counterspell
        if (Rules.ForkRods.Absorb(_world, caster, info)) return;   // request 397: a Rod of Absorption draws it in
        // Spell turning: the spell may come back on its caster, land on both or be lost.
        foreach (var landing in Rules.ForkSpellTurning.Divert(_world, caster, info, _world.System<Combat.CombatSystem>().Dice))
        {
            if (landing.Info.Turned) _turnedOn[caster.Id] = _world.Time + ContextSeconds;
            if (landing.DamageShare < 1f)
            {
                _shares.RemoveAll(s => s.Until <= _world.Time);
                _shares.Add((caster.Id, info.SpellId, landing.Info.Target, landing.DamageShare, landing.Other, _world.Time + ContextSeconds));
            }
            Land(caster, landing.Info, item, impactScript);
        }
    }

    // Spell turning in force: casters whose own spell is landing on them, and damage shared between a target and the caster.
    readonly Dictionary<uint, double> _turnedOn = new();
    readonly List<(uint Creator, int Spell, uint Target, float Share, uint Other, double Until)> _shares = new();

    /// <summary>The creature's own spell was turned back on it and is taking effect: it is hostile to itself for that spell's checks.</summary>
    public bool TurnedOnSelf(uint id) => _turnedOn.Count != 0 && _turnedOn.TryGetValue(id, out double until) && until > _world.Time;

    void Land(GameObject caster, SpellCastInfo info, Item? item, string? impactScript)
    {
        ImpactRuns++;
        _runsBySpell[info.SpellId] = _runsBySpell.GetValueOrDefault(info.SpellId) + 1;
        int full = info.MetaMagic;                               // what the caster chose; the script is shown ForkMetaMagic.ScriptMeta of it
        info.MetaMagicCast = full;
        info.MetaMagic = Rules.ForkMetaMagic.ScriptMeta(full);
        try { RunImpactScript(caster, info, item, impactScript, full); }
        finally { info.MetaMagic = full; }
        Rules.ForkBurrow.SpellLanded(_world, caster, info);
        Rules.ForkSceneFire.SpellLanded(_world, caster, info);   // request 735: water puts scene fires out
        Rules.ForkTaint.SpellLanded(_world, info);               // request 731: the spells that cleanse taint
        Rules.ForkLycanCure.SpellLanded(_world, caster, info);   // request 767: the spells that cure lycanthropy
        Rules.ForkDraconicFeats.SpellLanded(_world, caster, info);   // F8-81 Draconic Flight
        if (caster is Creature rite && info.SpellId == Rules.ForkDragonRite.EntrySpell) Rules.ForkDragonRite.Entered(_world, rite, -1, info.SpellId);   // request 425
    }

    void RunImpactScript(GameObject caster, SpellCastInfo info, Item? item, string? impactScript, int full)
    {
        var (later, critical) = (_laterRay, _rayCritical);
        (_laterRay, _rayCritical) = (false, false);
        caster.LastSpell = info;
        info.CastAt = _world.ActionClock(caster);
        if (item != null) info.CastItem = item.Id;
        var script = impactScript is { Length: > 0 } own ? (own == "****" ? "" : own) : SpellTable.ImpactScript(_world, info.SpellId);
        if (SpellTable.Hostile(_world, info.SpellId) && info.Target != caster.Id) BreakConcealment(caster);
        if (Combat.KensaiRules.Stores(_world, caster, info)) return;
        if (Rules.LegacyAbilities.Stores(_world, caster, info, item)) return;   // request 718
        if (Rules.ForkLivingSpell.Takes(_world, caster, info, item)) return;    // request 719
        Rules.ForkTemplateWards.Targeted(_world, caster, info);                  // request 719: a guarded mind
        // Request 661: Alter Self and the like under the new change of shape.
        if (caster is Creature changing && impactScript == null
            && Requests.ForkShiftRequests.Spell(_world, changing, info.SpellId, Math.Max(1, info.CasterLevel))) return;
        if ((script.Length == 0 && !ForkNativeSpells.Has(info.SpellId)) || _world.Scripts == null) return;   // request 621: a registered handler needs no script
        if (caster is Creature summoner && Rules.FamiliarStats.SummonByFeat(_world, summoner, info.FeatId, script)) return;
        if (Combat.OccultSlayerRules.Cloaks(_world, caster, info)) return;
        if (Rules.ForkCraftTalk.Take(_world, caster, info, script)) return;   // PRC8's crafting power: the game's windows
        var ctx = new EventContext().Set("SpellId", info.SpellId).Set("CasterLevel", info.CasterLevel)
            .Set(ForkCasts.EventKey, _world.System<ForkCasts>().Record(caster, info, full))
            .Set("SpellCast", info);
        if (info.FeatId >= 0) ctx.Set("SpellFeat", info.FeatId);
        if (info.CastItem != GameObject.InvalidId) ctx.Set("SpellCastItem", info.CastItem);
        using var prc = info.CastItem == GameObject.InvalidId ? Rules.CreatureRules.PrcCasterLevelAdjustment(_world, caster, info.ClassType) : null;
        using var prcDc = Rules.PrcSpellDc.Override(_world, caster, info);
        using var stacked = Combat.ForkStack.ScriptScope(_world, caster, info.FeatId);
        using var harmless = Combat.ForkStack.HarmlessScope(_world, caster, info.SpellId);
        var fx = _world.System<Rules.EffectSystem>();
        long mark = fx.LastId;
        if ((full & Rules.ForkMetaMagic.Persistent) == 0) fx.EndPersistWindow(caster.Id, info.SpellId);
        bool persistent = (full & Rules.ForkMetaMagic.Persistent) != 0, widen = (full & Rules.ForkMetaMagic.Widen) != 0, stretch;
        float longer = Rules.ForkSummoning.Stretch(_world, caster, info, full);   // Extend Spell together with Empower or Maximize; Extended Summoning
        stretch = longer > 1f;
        var knownAreas = persistent || widen || stretch ? _world.AllObjects.OfType<AreaOfEffect>().Select(a => a.Id).ToHashSet() : null;
        int outer = ImpactMeta;
        ImpactMeta = full;
        uint outerEmitter = ImpactEmitter;
        ImpactEmitter = info.Emitter;
        var locals = caster is Creature lc && info.CastItem == GameObject.InvalidId
            ? Rules.ForkRaceWords.ImpactLocals(_world, lc, info, full).Where(l => l.Local is not (DcLocal or PenetrationLocal)).ToList().ConvertAll(l => Rules.CreatureRules.AddToLocal(lc, l.Local, l.Amount)) : null;
        var shown = ShowImpact(caster, info);
        var outerCast = _running;
        _running = PushContext(caster.Id, info.SpellId, Rules.ForkMetaMagic.EngineEmpowers(full), critical, Rules.ForkMetaMagic.Classic(_world) ? 0 : Rules.ForkMetaMagic.ExaltedKind(full), info.IgnoreResist);
        bool preDone = info.PreCastDone && caster.Locals.Ints.TryAdd(Rules.ForkPreCast.DoneLocal, info.SpellId);
        try
        {
            // Turn Undead under the tabletop rules: the engine turns, the PRC script stays for what it doesn't cover.
            if (Combat.ForkTurning.Handles(_world, caster, info)) _world.System<Combat.ForkTurning>().Turn((Creature)caster);
            else if (!Rules.ForkMagicFang.Handle(_world, caster, info, full, ctx) && !ForkNativeSpells.Handle(_world, caster, info, full, ctx) && script.Length > 0) _world.Scripts.Run(script, caster.Id, ctx);   // request 621
        }
        finally
        {
            _running = outerCast; ImpactMeta = outer; ImpactEmitter = outerEmitter; shown?.Dispose(); locals?.ForEach(l => l.Dispose());
            if (preDone) caster.Locals.Ints.Remove(Rules.ForkPreCast.DoneLocal);
        }
        if (caster is Creature asker) Rules.ForkRaceWords.Take(_world, asker, info.FeatId);
        if (info.PreCastDone && caster is Creature sacrificer) Rules.ForkSpellRites.AfterImpact(_world, sacrificer, info.SpellId);
        Rules.ForkSenseSpells.SpellUsed(_world, caster, info.SpellId);
        Rules.ForkTraces.SpellUsed(_world, caster, info.SpellId, _world.Get(info.Target));
        if (stretch) fx.Stretch(mark, caster.Id, info.SpellId, longer, knownAreas);   // Extend Spell together with Empower or Maximize
        // Widen Spell: the area-effect objects it made are twice as big.
        if (widen && knownAreas != null)
            foreach (var aoe in _world.AllObjects.OfType<AreaOfEffect>().Where(a => !knownAreas.Contains(a.Id) && a.Creator == caster.Id && a.SpellId == info.SpellId))
            { Rules.ForkMetaMagic.WidenArea(aoe); _world.MarkChanged(aoe); }
        // Persistent Spell: what the spell put on its targets lasts a day (fork_metamagic.2da).
        if (persistent) fx.Persist(mark, caster.Id, info.SpellId, Rules.ForkMetaMagic.PersistentSeconds, knownAreas);
        // The module's own abilities (zh_ scripts) are not spells a smite can ride on.
        if (!later && info.CastItem == GameObject.InvalidId && !script.StartsWith("zh_", StringComparison.OrdinalIgnoreCase)) Smite(caster, info);
    }

    void Smite(GameObject caster, SpellCastInfo info)
    {
        if (caster is not Creature c || Rules.CreatureRules.SmiteVictim(_world, c, info.Target, info.TargetLocation) is not { } victim) return;
        c.Locals.Ints[Rules.CreatureRules.LocalSmite]--;
        c.Locals.Touch(Rules.CreatureRules.LocalSmite);
        var k = EffectConstants.Of(_world);
        var hurt = new Effect { Type = k.Damage, Creator = c.Id };
        hurt.Ints[0] = Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7);
        hurt.Ints[1] = 8; // DAMAGE_TYPE_MAGICAL
        _world.System<Rules.EffectSystem>().Apply(hurt, k.Instant, victim, 0);
    }

    /// <summary>
    /// Casts an item's spell property (iprp_spells.2da: SpellIndex, CasterLvl, InnateLvl) at once: the
    /// item activation path once charges are checked. Item spells use a fixed save DC of
    /// 10 + spell level + the minimum ability bonus for that level.
    /// </summary>
    public void CastFromItem(GameObject user, Item item, int iprpSpell, GameObject? target, Location location, int metaMagic = 0)
    {
        var iprp = _world.Resources.TwoDA("iprp_spells");
        int spell = iprp.GetInt(iprpSpell, "SpellIndex", -1);
        if (spell < 0) return;
        int level = iprp.GetInt(iprpSpell, "InnateLvl", SpellTable.Innate(_world, spell));
        var info = new SpellCastInfo
        {
            SpellId = spell,
            CasterLevel = Math.Max(1, iprp.GetInt(iprpSpell, "CasterLvl", 1)),
            ClassType = NwRules.ClassInvalid,
            SaveDC = 10 + level + level / 2,
            SpellLevel = level,
            MetaMagic = metaMagic,
            CastItem = item.Id,
            Target = target?.Id ?? GameObject.InvalidId,
            TargetLocation = target != null ? TargetLocationOf(target) : location,
        };
        int mastery = Rules.ForkEberronFeats.Wand(_world, user, item);   // request 474: Wand Mastery
        info.SaveDC += mastery; info.CasterLevel += mastery;
        if (user is Creature c) c.LastItemCasterLevel = info.CasterLevel;
        RunImpact(user, info, item);
    }

    /// <summary>Where a target object is for GetSpellTargetLocation (an item's holder when it is in an inventory).</summary>
    public Location TargetLocationOf(GameObject target)
    {
        if (target is Item item && item.Area == null && _world.Inventory.Owner(item) is { } holder) return holder.Location;
        return target.Location;
    }

    /// <summary>Hostile spellcasting ends normal invisibility, sanctuary and etherealness.</summary>
    void BreakConcealment(GameObject caster)
    {
        var k = EffectConstants.Of(_world);
        int invis = k["EFFECT_TYPE_INVISIBILITY"], normal = k["INVISIBILITY_TYPE_NORMAL"];
        int sanctuary = k["EFFECT_TYPE_SANCTUARY"], ethereal = k["EFFECT_TYPE_ETHEREAL"];
        if (!caster.Effects.Any(e => (e.Type == invis && e.Ints[0] == normal) || e.Type == sanctuary || e.Type == ethereal)) return;
        _world.System<EffectSystem>().RemoveWhere(caster, e => (e.Type == invis && e.Ints[0] == normal) || e.Type == sanctuary || e.Type == ethereal);
    }

    /// <summary>Areas of effect created by a spell inherit its context (caster level, metamagic, class, save DC).</summary>
    void OnObjectAdded(GameObject o)
    {
        if (o is not AreaOfEffect aoe || aoe.LastSpell != null) return;
        var creator = _world.Get(aoe.Creator);
        var info = creator?.LastSpell;
        if (creator == null || info == null || info.SpellId != aoe.SpellId || aoe.SpellId < 0) return;
        var copy = info.Copy();
        if (copy.SaveDC < 0) copy.SaveDC = CreatureRules.SpellSaveDC(_world, creator);
        if (aoe.CasterLevel > 0) copy.CasterLevel = aoe.CasterLevel;
        else aoe.CasterLevel = copy.CasterLevel;
        copy.AreaDc = AreaDc(creator, info);
        aoe.LastSpell = copy;
    }

    // ------------------------------------------------------------------ targeting

    /// <summary>SetSpellTargetingData: overrides the spells.2da targeting shape for one player this session.</summary>
    public void SetTargeting(Creature player, int spell, int shape, float sizeX, float sizeY, int flags)
    {
        _targeting[(player.Id, spell)] = new TargetingData(shape, sizeX, sizeY, flags);
        _world.Output?.Notify("spell-targeting", player, new { spell, shape, sizeX, sizeY, flags }, player);
    }

    public TargetingData? Targeting(Creature player, int spell) =>
        _targeting.TryGetValue((player.Id, spell), out var t) ? t : null;

    // ------------------------------------------------------------------ counterspells

    static readonly int[] DispelLadder = { 94, 41, 67, 122 }; // lesser dispel, dispel magic, greater dispelling, disjunction
    static readonly string[] DispelThresholds =
    {
        "COUNTERSPELL_LESSER_DISPEL_THRESHOLD", "COUNTERSPELL_DISPEL_THRESHOLD",
        "COUNTERSPELL_GREATER_DISPEL_THRESHOLD", "COUNTERSPELL_MORDENKAINENS_DISJUNCTION",
    };
    static readonly int[] DispelDefaults = { 2, 3, 5, 9 };

    /// <summary>
    /// A creature started casting: anyone counterspelling it (ActionCounterSpell at the front of its queue)
    /// identifies the spell (Spellcraft DC 15 + spell level) and spends the same spell, a spells.2da counter
    /// spell, or a dispel strong enough for the level. Returns the counterspeller, or null.
    /// </summary>
    public Creature? TryCounter(GameObject caster, SpellCastInfo info)
    {
        if (caster.Area == null) return null;
        int level = Math.Max(0, info.SpellLevel);
        foreach (var c in caster.Area.Objects.OfType<Creature>().ToList())
        {
            if (c == caster || c.IsDead || c.Actions.Count == 0 || c.Actions[0] is not CounterSpellAction cs || cs.Target != caster.Id) continue;
            if (Rules.ForkRods.CounterFire(_world, c, info, info.TargetLocation.Position != default ? info.TargetLocation.Position : _world.Get(info.Target)?.Position ?? caster.Position)) { cs.Countered = true; Notify("spell-countered", caster, new { spell = info.SpellId, counter = info.SpellId, by = c.Id }); return c; }
            if (!CreatureRules.SkillCheck(_world, c, 16, 15 + level + Rules.ForkSpellThematics.Dc(_world, caster))) continue; // SKILL_SPELLCRAFT
            var candidates = new List<int> { info.SpellId, SpellTable.Counter1(_world, info.SpellId), SpellTable.Counter2(_world, info.SpellId) };
            for (int i = 0; i < DispelLadder.Length; i++)
                if (level <= Ruleset.Int(_world, DispelThresholds[i], DispelDefaults[i])) candidates.Add(DispelLadder[i]);
            foreach (int counter in candidates.Where(s => s >= 0).Distinct())
            {
                var slot = SpellSlots.Find(_world, c, counter, SpellSlots.MetaAny, -1, 0, false);
                if (slot == null) continue;
                SpellSlots.Spend(_world, c, slot);
                cs.Countered = true;
                Notify("spell-countered", caster, new { spell = info.SpellId, counter, by = c.Id });
                _world.Output?.PlayAnimationClip(c, "castout", 1, 1f);
                return c;
            }
            // Request 768 (spontaneous dispelling): prepared levels of 4 make a dispel magic, of 7 a greater one for a caster of 11th level.
            if (c.Locals.Ints.GetValueOrDefault(SpellSlots.SpontDispelLocal) != 0
                && (level <= Ruleset.Int(_world, DispelThresholds[1], DispelDefaults[1]) && SpellSlots.SpendPreparedTotal(_world, c, -1, 4) > 0
                    || c.Classes.Any(cc => cc.Level >= 11) && level <= Ruleset.Int(_world, DispelThresholds[2], DispelDefaults[2]) && SpellSlots.SpendPreparedTotal(_world, c, -1, 7) > 0))
            {
                cs.Countered = true;
                Notify("spell-countered", caster, new { spell = info.SpellId, counter = DispelLadder[1], by = c.Id });
                _world.Output?.PlayAnimationClip(c, "castout", 1, 1f);
                return c;
            }
            if (Rules.ForkRaceFeats.Counter(_world, c, info.SpellId, level) is { } higher)   // Improved Counterspell (spellscale meditation)
            {
                SpellSlots.Spend(_world, c, higher);
                cs.Countered = true;
                Notify("spell-countered", caster, new { spell = info.SpellId, counter = info.SpellId, by = c.Id });
                _world.Output?.PlayAnimationClip(c, "castout", 1, 1f);
                return c;
            }
        }
        return null;
    }

    // ------------------------------------------------------------------ client data

    /// <summary>Tells clients in the subject's area.</summary>
    public void Notify(string kind, GameObject subject, object data)
    {
        if (subject is Areas.Area || subject.Area != null) _world.Output?.Notify(kind, subject, data);
    }

    public static float[] Vec(Vector3 v) => new[] { v.X, v.Y, v.Z };
}
