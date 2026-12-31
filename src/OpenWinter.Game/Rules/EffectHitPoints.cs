using OpenWinter.Game.Objects;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>What a hit did against a target's defences, for combat feedback.</summary>
public sealed class DamageBreakdown
{
    /// <summary>Damage that got through, by DAMAGE_TYPE_* (0 for a type that was all taken away).</summary>
    public readonly Dictionary<int, int> Dealt = new();
    /// <summary>Points taken by immunity, by type.</summary>
    public readonly Dictionary<int, int> Immunity = new();
    public int Resistance, Reduction;
    /// <summary>The target was plot: nothing at all got through.</summary>
    public bool Plot;
}

/// <summary>
/// Hit point changes shared by effects and combat: healing, damage (after damage
/// immunity, resistance, reduction and temporary hit points), dying and death.
///
/// Damage on creatures fires ScriptDamaged and death fires ScriptDeath with event key
/// "Killer"; for player characters the module's Mod_OnPlrDying ("PlayerDying") runs when
/// they drop to 0..-9 and Mod_OnPlrDeath ("PlayerDied") at -10 or below. Placeables and
/// doors fire OnDamaged / OnDeath and are destroyed. Damage event keys: "Damager" (object),
/// "TotalDamage" (int), "Damage:&lt;DAMAGE_TYPE_* bit&gt;" (int per type), "DamagePower".
/// Events run on the next world step, like the original's event queue.
/// </summary>
public static class HitPoints
{
    /// <summary>Raised when damage lands: target, damager id, damage per DAMAGE_TYPE_* bit, total.</summary>
    public static event Action<GameObject, uint, IReadOnlyDictionary<int, int>, int>? Damaged;
    /// <summary>Raised when an object dies: victim, killer id.</summary>
    public static event Action<GameObject, uint>? Died;

    public const int PlayerDeathThreshold = -10;
    /// <summary>Creature local int 1: no dying, it is destroyed at 0 hit points (tabletop rules).</summary>
    public const string DiesAtZeroLocal = "OW_DIES_AT_ZERO";

    /// <summary>
    /// The hit points at which a creature is dead rather than dying: -10, or for player characters the limit
    /// NWNX_TWEAKS_PLAYER_DYING_HP_LIMIT sets. A death leaves one below it, and a blow past that is a spectacular one.
    /// </summary>
    public static int DeathThreshold(World world, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(DiesAtZeroLocal) != 0 && Combat.ForkClassRules.Pnp(world) ? 0 :   // request 780: destroyed at 0 (a construct's way)
        (c.IsPC ? Nwnx.Plugins.NwnxTweaks.Of(world).PlayerDyingHpLimit : PlayerDeathThreshold) - (Combat.ForkClassRules.Pnp(world) ? Math.Max(0, c.Locals.Ints.GetValueOrDefault(DeathLowerLocal)) : 0);

    /// <summary>
    /// Request 626 item 4: creature local int, how many points lower than usual the creature's death threshold is (the soul meld's Rage Claws: 3 for each point of essentia; tabletop rules only).
    /// A script that changes it calls <see cref="Recheck"/> (NWNX OpenWinter.RecheckDeath) so a creature that is now below the new threshold dies. The "on its feet and fighting until the threshold" half is <see cref="ForkFerocity.Local"/> (OW_FEROCITY 1), already there.
    /// </summary>
    public const string DeathLowerLocal = "OW_DEATH_LOWER";

    /// <summary>Whether a creature below its death threshold dies now (after the threshold was raised again). True when it died.</summary>
    public static bool Recheck(World world, Creature c)
    {
        if (c.IsDead || c.Area == null || c.CurrentHitPoints > 0 || c.CurrentHitPoints > DeathThreshold(world, c)) return false;
        Die(world, c, GameObject.InvalidId);
        return true;
    }

    [Nwnx.NwnxFunc("OpenWinter", "RecheckDeath")]
    static void RecheckDeathCall(Nwnx.NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.Push(c != null && Recheck(n.World, c) ? 1 : 0);
    }

    internal const int PhysicalTypes = 1 | 2 | 4, BaseWeaponDamage = 4096;

    /// <summary>
    /// 不该参与伤害播报的物体：没有生命值的，或者标记为静态（纯装饰）的可放置物。
    /// 有血量且非静态的（门、查询台等）照常播报真实伤害。
    /// </summary>
    public static bool Indestructible(GameObject o) =>
        o is not Creature && (Maximum(o) <= 0 || o is Placeable { Static: true });

    /// <summary>有生命值但不掉血（剧情标记）：伤害照常播报，血条不动。</summary>
    public static bool TakesNoDamage(GameObject o) => o.Plot;

    public static int Current(GameObject o) => o switch
    {
        Creature c => c.CurrentHitPoints,
        Placeable p => p.CurrentHitPoints,
        Door d => d.CurrentHitPoints,
        _ => 0,
    };

    public static int Maximum(GameObject o) => o switch
    {
        Creature c => c.MaxHitPoints,
        Placeable p => p.HitPoints,
        Door d => d.HitPoints,
        _ => 0,
    };

    static void Set(GameObject o, int hp)
    {
        switch (o)
        {
            case Creature c: c.CurrentHitPoints = hp; break;
            case Placeable p: p.CurrentHitPoints = hp; break;
            case Door d: d.CurrentHitPoints = hp; break;
        }
    }

    public static bool IsDead(GameObject o) => o is Creature { IsDead: true } or Door { Broken: true } || o.IsDestroyed;

    /// <summary>Heals up to the maximum. Returns the hit points restored. The dead can't be healed.</summary>
    public static int Heal(World world, GameObject target, int amount)
    {
        if (target is Creature init) CreatureRules.EnsureInit(world, init);
        if (amount <= 0 || IsDead(target)) return 0;
        if (target is Creature blocked && ForkTemplateCond.CureBlocked(blocked)) return 0;   // request 589: a template's cureblock
        if (target is Creature unhealing && ForkConstruct.NoHeal(unhealing)) return 0;   // request 734: a simulacrum
        int cur = Current(target), max = Maximum(target);
        if (cur >= max) return 0;
        int now = Math.Min(max, cur + amount);
        Set(target, now);
        world.MarkChanged(target);
        world.Output?.Notify("hp-change", target, new { target = target.Id, amount = now - cur, type = 0, combat = false });
        if (cur <= 0 && now > 0 && target is Creature { IsPC: true } risen) StopDying(world, risen);
        if (cur < 0 && now >= 0 && target is Creature { IsPC: false } upAgain) ForkConstruct.Up(world, upAgain);   // request 485: no longer inert
        return now - cur;
    }

    /// <summary>
    /// A dying player healed above 0 (dying, measured on nwmain): commandable again, and its hit point change when
    /// dying effects end (each adding its change once more as it goes, which can pass the maximum).
    /// </summary>
    static void StopDying(World world, Creature c)
    {
        c.Commandable = true;
        var k = EffectConstants.Of(world);
        world.System<EffectSystem>().RemoveWhere(c, e => e.Type == k.HitPointChangeWhenDying);
    }

    /// <summary>
    /// A player dropping from above 0 to dying: the original makes it uncommandable at once and it drops what it
    /// was doing; it lies down (the client's death pose) until healed, raised or dead.
    /// </summary>
    static void StartDying(World world, Creature pc)
    {
        ActionQueues.Clear(world, pc);
        Movement.Stop(pc);
        pc.Commandable = false;
        world.MarkChanged(pc);
    }

    /// <summary>Deals one type of damage. Returns the hit points actually lost.</summary>
    public static int Damage(World world, GameObject target, uint damager, int amount, int damageType, int power = 0) =>
        Damage(world, target, damager, new Dictionary<int, int> { [damageType] = amount }, power);

    /// <summary>
    /// Deals damage by DAMAGE_TYPE_* bit (combat passes the whole hit at once). Applies damage
    /// immunity (effects and items), resistance (best one, using up limited resistances),
    /// damage reduction against physical damage of lower <paramref name="power"/>, and temporary
    /// hit points. Ranged-only resistances and reductions apply when <paramref name="ranged"/>.
    /// Returns the hit points actually lost.
    /// </summary>
    /// <param name="combat">A weapon hit: the client already shows it from the attack notify, so the hp-change notify says so.</param>
    /// <param name="unresisted">The part of each type's damage that no immunity or resistance touches (a weapon hit's damage effects).</param>
    /// <param name="breakdown">Filled with what got through and what immunity, resistance and reduction took (combat feedback).</param>
    /// <param name="spellId">The spell the damage comes from, or -1.</param>
    /// <param name="weaponStyle">Reported like a weapon hit (physical damage as base weapon damage) without being one.</param>
    /// <param name="defended">The amounts already got past the target's defences (keys as given, zeros kept).</param>
    public static int Damage(World world, GameObject target, uint damager, IReadOnlyDictionary<int, int> byType, int power = 0, bool ignoreReductions = false, bool ranged = false,
        bool combat = false, IReadOnlyDictionary<int, int>? unresisted = null, DamageBreakdown? breakdown = null, int spellId = -1, bool weaponStyle = false,
        bool defended = false, BlowTraits? traits = null, bool alreadyNonlethal = false)
    {
        if (IsDead(target) || target is Creature { Player.IsAreaLoading: true } || target is not (Creature or Placeable or Door)) return 0;
        if (Indestructible(target) || ForkTimeStop.HeldFrom(target, world.Get(damager))) return 0;
        if (Combat.ForkSoleFoe.Blocks(world, target, damager)) return 0;   // request 719: only its singular enemy harms it
        if (target is Placeable wallTarget) byType = WorldObjects.ForkWall.Taken(wallTarget, spellId, byType);   // 接口 417 item 7: a wall a spell breaks, damage it fears
        // A creature in a shell (Ectoplasmic Cocoon): the shell takes the damage instead.
        if (target is Creature encased && Combat.ForkEncase.Absorb(world, encased, byType.Values.Where(v => v > 0).Sum())) return 0;
        // Request 431: a shield guardian takes half of what its wearer would.
        if (target is Creature warded) byType = Combat.ForkShieldGuardian.Divert(world, warded, damager, byType);
        if (combat && target is Creature ally && ForkLuckFeats.Redirect(world, ally, damager, byType)) return 0;   // request 736-4
        ForkFireInArea.Note(world, target, damager, byType, spellId);   // request 441 (1)
        // request 706-2: a damage bonus the one dealing it kept for its next damage roll
        if (damager != target.Id && world.Get(damager) is Creature dealer && byType.FirstOrDefault(x => x.Value > 0) is { Value: > 0 } first
            && ForkOnceEffect.TakeAimed(world, dealer, ForkOnceEffect.Damage, target, spellId) is > 0 and var kept)
            byType = new Dictionary<int, int>(byType) { [first.Key] = first.Value + kept };
        if (target is Creature init) CreatureRules.EnsureInit(world, init);
        var k = EffectConstants.Of(world);
        var effects = world.System<EffectSystem>();
        weaponStyle |= combat;
        if (combat && target.Plot)
        {
            // A plot target takes a weapon hit as 0 physical damage, and OnDamaged still runs, as in the original.
            if (breakdown != null) breakdown.Plot = true;
            var none = new Dictionary<int, int> { [BaseWeaponDamage] = 0 };
            CreatureRules.RecordDamage(target, world.Get(damager), none);
            var pctx = new EventContext().Set("Damager", damager).Set("TotalDamage", 0).Set("DamagePower", power).Set("Damage:" + BaseWeaponDamage, 0);
            world.After(0, () => world.RunEvent(target, target is Creature ? "ScriptDamaged" : "OnDamaged", pctx));
            return 0;
        }

        if (!weaponStyle && !defended && target is Creature ghost) byType = Combat.ForkIncorporeal.Corporeal(world, ghost, world.Get(damager), spellId, byType);   // 接口 165
        // NWNX_Damage: scripted damage meets the damage event before the target's defences, a weapon-style hit after them.
        if (!weaponStyle && !defended && Nwnx.Plugins.DamagePlugin.RunDamageEvent(world, target, damager, byType, spellId) is { } scripted)
        {
            byType = scripted;
            unresisted = null;
        }
        Dictionary<int, int> dealt = defended
            ? byType.Where(kv => kv.Value >= 0).ToDictionary(kv => kv.Key, kv => kv.Value)
            : Defend(world, target, damager, byType, power, ignoreReductions, ranged, unresisted, breakdown, consume: true, traits);
        // 接口 153: a shield the target stands in soaks up damage from outside it.
        if (target.Area?.Objects.Any(o => o is AreaOfEffect { AbsorbLeft: > 0 }) == true)
        {
            dealt = new Dictionary<int, int>(dealt);
            ForkAreaShields.Absorb(world, target, damager, dealt);
        }
        if (target is Creature epicTarget) dealt = ForkEpicShields.Filter(world, epicTarget, damager, dealt, ranged, combat);   // epic spells that wait on a blow
        // Damage a poison's script deals to the poisoned creature is the poison's: less for those it harms less.
        if (target is Creature poisoned && effects.PoisonScripting.Contains(poisoned.Id))
            dealt = ForkPoison.Reduce(world, poisoned, dealt).ToDictionary(kv => kv.Key, kv => kv.Value);

        // fork_energyheal: an energy this creature feeds on heals it instead of harming it.
        int fed = 0;
        if (target is Creature && !weaponStyle)
        {
            dealt = new Dictionary<int, int>(dealt);
            fed = ForkEnergyHeal.Convert(world, target, dealt);
        }

        // Weapon hits report their physical damage as base weapon damage, and every type they carried even when
        // nothing of it got through, as the original does.
        Dictionary<int, int>? reported = null;
        if (weaponStyle)
        {
            reported = new Dictionary<int, int>();
            if (defended) foreach (var (type, amount) in dealt) reported[type] = amount;
            else
                foreach (var (type, raw) in byType)
                {
                    if (raw <= 0) continue;
                    int key = (type & PhysicalTypes) != 0 ? BaseWeaponDamage : type;
                    reported[key] = reported.GetValueOrDefault(key) + dealt.GetValueOrDefault(type);
                }
            if (Nwnx.Plugins.DamagePlugin.RunDamageEvent(world, target, damager, reported, spellId) is { } changed)
                reported = dealt = changed;
        }
        if (breakdown != null && (defended || reported == dealt))
        {
            breakdown.Dealt.Clear();
            foreach (var (type, amount) in dealt) breakdown.Dealt[type] = amount;
        }

        if (fed > 0) Heal(world, target, fed);
        int total = dealt.Values.Where(v => v > 0).Sum();
        if (total <= 0) return 0;
        Combat.ForkDeeds.Hurt(world, target, damager, combat);
        // 九剑：冥想恢复被打断（规则上「一旦被打断，这次恢复就作废」）
        if (target is Creature { IsPC: true } meditating && PrcManeuvers.InterruptMeditation(meditating))
            world.Output?.FloatingText(meditating, "The meditation was interrupted; the recovery failed", false);
        if (target is Creature { IsPC: true } trader) world.System<Requests.BarterService>().Interrupt(trader);
        // A master hurt while its player controls the familiar takes control back first, so the player
        // character rules (dying, OnPlayerDying/Death, no corpse decay) apply to it.
        if (target is Creature { FamiliarController: { PartyControl: false } } possessedMaster)
            world.System<Players.FamiliarPossession>().ReleaseControl(possessedMaster);

        // Request 732: to a regenerating creature most damage is nonlethal; temporary hit points don't meet that part.
        int softened = !alreadyNonlethal && target is Creature regrows && !TakesNoDamage(target) ? ForkRegeneration.Nonlethal(world, regrows, dealt, traits) : 0;

        // Temporary hit points go first, oldest effect first.
        int hpLoss = total - softened;
        foreach (var e in EffectQueries.Active(target, k.TemporaryHitpoints, ignoreVersus: true).ToList())
        {
            if (hpLoss <= 0) break;
            int take = Math.Min(hpLoss, e.Ints[0]);
            e.Ints[0] -= take;
            hpLoss -= take;
            // A polymorph's bonus hit points running out doesn't end the polymorph.
            if (e.Ints[0] <= 0)
            {
                if (e.Hidden && target.Effects.Any(x => x.LinkId == e.LinkId && x.Type == k["EFFECT_TYPE_POLYMORPH"])) effects.RemoveOnly(target, e);
                else effects.Remove(target, e);
            }
        }

        int before = Current(target);
        bool noDamage = TakesNoDamage(target);
        if (!noDamage && hpLoss > 0)
        {
            // Request 665: creatures that share a life pool split the damage.
            int after = target is Creature shares ? ForkConstructTricks.Share(world, shares, hpLoss, damager) : before - hpLoss;
            if (target is Creature { IsImmortal: true } && after < 1) after = Math.Min(before, 1);
            Set(target, after);
        }
        if (softened > 0 && target is Creature healer) Nonlethal.Add(world, healer, softened);
        // Each hit asks a caster for its own Concentration check (CastSpellAction).
        if (target is Creature { Actions.Count: > 0 } caster && caster.Actions[0] is Spells.CastSpellAction cast) cast.TookDamage(total);
        if (target is Creature { Actions.Count: > 0 } own && own.Actions[0] is ForkEpicCasting.EpicCastAction epic) epic.TookDamage(world, own, total);
        // So does a spell kept up by concentration (ForkConcentration).
        if (target is Creature keeper && keeper.Locals.Strings.ContainsKey(ForkConcentration.Local)) ForkConcentration.TookDamage(world, keeper, total);
        if (target is Creature singer) ForkSongs.TookDamage(world, singer, total);
        if (total > 0 && target is Creature watcher) ForkSpellthief.TookDamage(world, watcher, total);
        world.MarkChanged(target);
        // Damage wakes a sleeper (nwserver, parity suite condition_actions: sleep.wake.after; no other condition breaks).
        if (total > 0 && target is Creature && target.Effects.Any(e => e.Type == NwRules.EffectSleep))
            effects.RemoveWhere(target, e => e.Type == NwRules.EffectSleep);
        // So does it a fascinated one (PnP; ForkConditions).
        if (total > 0) ForkConditions.TookDamage(world, target, world.Get(damager));
        // Hurt on a rock face: a Climb check or a fall (tabletop rules).
        if (!noDamage && total > 0 && target is Creature climber) { ForkClimb.TookDamage(world, climber); ForkBalance.TookDamage(world, climber); }
        // Request 642: massive damage, asked once the blow has been dealt with.
        if (!noDamage && target is Creature struck && ForkMassiveDamage.Applies(world, struck, hpLoss)) world.After(0, () => ForkMassiveDamage.Check(world, struck, damager, hpLoss));

        reported ??= dealt;
        CreatureRules.RecordDamage(target, world.Get(damager), reported);
        // Direct positive HP loss enters combat before OnDamaged; ordinary weapon hits
        // retain their existing round/LastHostile handling in CombatSystem.Resolve. Scripted damage on a plot
        // creature, which loses nothing, puts it in combat too (nwserver trap_crit_ctl cplot: 6 of 6).
        if (!combat && (Current(target) < before || softened > 0 || target.Plot && byType.Values.Any(v => v > 0)))
            world.System<CombatSystem>().RecordScriptHostility(world.Get(damager), target, world.Time, damage: true);
        // Floating numbers: the largest damage type picks the colour.
        world.Output?.Notify("hp-change", target, new { target = target.Id, source = damager, amount = noDamage ? 0 : -total, type = dealt.MaxBy(kv => kv.Value).Key, combat });
        var ctx = new EventContext().Set("Damager", damager).Set("TotalDamage", total).Set("DamagePower", power);
        foreach (var (type, amount) in reported) ctx.Set("Damage:" + type, amount);
        // A creature the damage killed doesn't hear OnDamaged, by weapon or by script (nwserver, parity suite
        // combat_hitdelay kill.damaged.events / skill.damaged.events); OnDeath runs instead.
        world.After(0, () => { if (target is not Creature { IsDead: true }) world.RunEvent(target, target is Creature ? "ScriptDamaged" : "OnDamaged", ctx); });
        ForkRelicEffects.Hurt(world, target, damager, critical: false);   // request 598
        Damaged?.Invoke(target, damager, dealt, total);
        world.System<ForkRollLog>().Hurt(target, damager, spellId, total);   // 689
        if (target is Creature carrier) ForkItemSaves.Struck(world, carrier, spellId, total);   // request 743-2

        CheckDeath(world, target, damager, before, spellId);
        return before - Current(target) + softened;      // 732: what became nonlethal was dealt too
    }

    /// <summary>A creature's local int: its hardness (a construct such as a psicrystal).</summary>
    public const string HardnessLocal = "OW_HARDNESS";

    public const string AbsorbedEvent = "OW_ON_DAMAGE_ABSORBED";

    /// <summary>Request 563 item 13: tells <see cref="AbsorbedEvent"/>'s listeners, once the blow is worked out, what a resistance took off.</summary>
    static void NoteAbsorbed(World world, GameObject target, uint damager, int type, int amount, string tag) =>
        world.After(0, () =>
        {
            if (target.IsDestroyed || Nwnx.NwnxEvent.Begin(world, AbsorbedEvent, target) is not { } ev) return;
            ev.Add("TYPE", type).Add("AMOUNT", amount).Add("TAG", tag).AddObject("DAMAGER", damager);
            ev.Fire();
        });

    /// <summary>
    /// What of each damage type gets past the target's defences: immunity (vulnerability adds), the best resistance,
    /// then damage reduction against physical damage the power doesn't overcome. With <paramref name="consume"/>
    /// limited resistances and reductions are used up and <paramref name="breakdown"/> is filled; without, nothing
    /// changes (a preview of a hit).
    /// </summary>
    public static Dictionary<int, int> Defend(World world, GameObject target, uint damager, IReadOnlyDictionary<int, int> byType, int power, bool ignoreReductions,
        bool ranged, IReadOnlyDictionary<int, int>? unresisted, DamageBreakdown? breakdown, bool consume, BlowTraits? traits = null)
    {
        var k = EffectConstants.Of(world);
        var effects = world.System<EffectSystem>();
        var source = world.Get(damager);
        if (!consume) breakdown = null;
        var dealt = new Dictionary<int, int>();
        foreach (var (type, raw) in byType)
        {
            int free = Math.Clamp(unresisted?.GetValueOrDefault(type) ?? 0, 0, Math.Max(0, raw));
            int amount = raw - free;
            if (free > 0) dealt[type] = free;
            if (amount <= 0) continue;
            if (!ignoreReductions)
            {
                // Immunity percentage (vulnerability lowers it below zero).
                int pct = 0;
                foreach (var e in EffectQueries.Active(target, k.DamageImmunityIncrease, source))
                    if ((e.Ints[0] & type) != 0) pct += e.Ints[1];
                foreach (var e in EffectQueries.Active(target, k.DamageImmunityDecrease, source))
                    if ((e.Ints[0] & type) != 0) pct -= e.Ints[1];
                pct += ItemPropertyRules.ItemDamageImmunity(world, target, type);
                pct = Math.Clamp(pct, -100, 100);
                // Immunity takes at least 1 point (rounding down otherwise); vulnerability adds the rounded-down extra.
                int immune = pct > 0 ? Math.Min(amount, Math.Max(1, amount * pct / 100)) : amount * pct / 100;
                amount -= immune;
                if (immune > 0 && breakdown != null) breakdown.Immunity[type] = breakdown.Immunity.GetValueOrDefault(type) + immune;

                // Resistance: the best single source applies.
                Effect? bestEffect = null;
                int best = ItemPropertyRules.ItemDamageResistance(world, target, type);
                foreach (var e in EffectQueries.Active(target, k.DamageResistance, source))
                    if ((e.Ints[0] & type) != 0 && e.Ints[1] > best && (ranged || e.Ints[3] == 0)) { best = e.Ints[1]; bestEffect = e; }
                if (best > 0) best = Math.Max(0, best - ForkSpellthief.ResistanceLoss(world, target, type));   // stolen by a Spellthief
                if (best > 0 && source is Creature caster && world.System<Spells.SpellSystem>().RunningSpell(caster.Id) is >= 0 and var running)
                    best = Math.Max(0, best - CreatureRules.ForkMagicBonus(world, caster, CreatureRules.MagicIgnoreResist, running));   // request 611: Kind IGNORERESIST
                if (best > 0 && ForkMetaMagic.IsEnergyDamage(type)) best = Math.Max(0, best - world.System<Spells.SpellSystem>().ResistPassing);   // request 768 (1)
                int absorbed = Math.Min(amount, best);
                if (bestEffect != null && bestEffect.Ints[2] > 0)
                {
                    absorbed = Math.Min(absorbed, bestEffect.Ints[2]);
                    if (consume)
                    {
                        bestEffect.Ints[2] -= absorbed;
                        if (bestEffect.Ints[2] <= 0) effects.Remove(target, bestEffect);
                    }
                }
                amount -= absorbed;
                if (breakdown != null) breakdown.Resistance += absorbed;
                if (consume && absorbed > 0 && target is Creature) NoteAbsorbed(world, target, damager, type, absorbed, bestEffect?.Tag ?? "");
            }
            if (amount > 0) dealt[type] = dealt.GetValueOrDefault(type) + amount;
        }

        // A creature's hardness (OW_HARDNESS) comes off the whole blow, the physical damage first; adamantine passes any under 20.
        if (!ignoreReductions && target is Creature hard && hard.Locals.Ints.GetValueOrDefault(HardnessLocal) is > 0 and var hardness
            && !(traits is { } with && ((with & BlowTraits.IgnoresHardness) != 0 || hardness < 20 && (with & BlowTraits.Adamantine) != 0)))
        {
            hardness = ForkBonuses.CutHardness(world, source as Creature, hardness);   // requests 396 and 774: OW_Grant "HardnessHalf", "HardnessCut"
            foreach (var type in dealt.Keys.OrderBy(t => (t & PhysicalTypes) != 0 ? 0 : 1).ToList())
            {
                int take = Math.Min(hardness, dealt[type]);
                if (take <= 0) continue;
                dealt[type] -= take;
                hardness -= take;
                if (dealt[type] == 0) dealt.Remove(type);
                if (breakdown != null) breakdown.Resistance += take;
            }
        }

        // Damage reduction soaks physical damage the hit's power doesn't overcome.
        if (!ignoreReductions && !LegacyAbilities.Insight(source, target) && !ForkTemplates.DefencesOpen(world, target))
        {
            int physical = dealt.Where(kv => (kv.Key & PhysicalTypes) != 0).Sum(kv => kv.Value);
            if (physical > 0)
            {
                Effect? bestEffect = null;
                var blow = ForkReduction.Blow(world, power, traits, dealt.Where(kv => kv.Value > 0).Aggregate(0, (bits, kv) => bits | kv.Key));
                blow = ForkTemplates.SwapReduction(target, blow);   // request 780
                int soak = ItemPropertyRules.ItemDamageReduction(world, target, blow);
                foreach (var e in EffectQueries.Active(target, k.DamageReduction, source))
                    if (blow.StoppedBy(e) && e.Ints[0] > soak && (ranged || e.Ints[3] == 0)) { soak = e.Ints[0]; bestEffect = e; }
                int lowered = target is Creature worn ? ForkLowerReduction.Of(worn) : 0;   // 677 B: off every reduction it has
                int absorbed = Math.Min(physical, Math.Max(0, soak - lowered));
                if (bestEffect != null && bestEffect.Ints[2] > 0)
                {
                    absorbed = Math.Min(absorbed, bestEffect.Ints[2]);
                    if (consume)
                    {
                        bestEffect.Ints[2] -= absorbed;
                        if (bestEffect.Ints[2] <= 0) effects.Remove(target, bestEffect);
                    }
                }
                absorbed += Math.Min(physical - absorbed, Math.Max(0, ForkFeatGifts.StackedReduction(world, target) - lowered));   // feats' x/–, on top
                if (breakdown != null) breakdown.Reduction += absorbed;
                foreach (var type in dealt.Keys.Where(t => (t & PhysicalTypes) != 0).ToList())
                {
                    if (absorbed <= 0) break;
                    int take = Math.Min(absorbed, dealt[type]);
                    dealt[type] -= take;
                    absorbed -= take;
                }
            }
        }
        if (breakdown != null)
            foreach (var (type, raw) in byType)
                if (raw > 0) breakdown.Dealt[type] = breakdown.Dealt.GetValueOrDefault(type) + dealt.GetValueOrDefault(type);
        return dealt;
    }

    /// <summary>After hit points dropped from <paramref name="before"/>: dying for PCs, death for everything at its threshold.</summary>
    public static void CheckDeath(World world, GameObject target, uint killer, int before, int spellId = -1)
    {
        int hp = Current(target);
        if (hp > 0 || IsDead(target)) return;
        // Ferocity (request 341): on its feet and fighting until its death threshold.
        if (target is Creature fierce && hp > DeathThreshold(world, fierce) && ForkFerocity.Fights(world, fierce)) return;
        // Request 485: a living construct at 0 is disabled and at -1 to -9 inert (a creature of the world falls paralysed, a player is held stable below), and does not die until its threshold.
        if (target is Creature { IsPC: false } inert && hp > DeathThreshold(world, inert) && ForkConstruct.Inert(world, inert)) { ForkConstruct.Down(world, inert, hp < 0); return; }
        // Request 780: a vampire with a coffin goes to it as mist.
        if (target is Creature { IsImmortal: false, Plot: false } misted && ForkTemplateVampire.ToCoffin(world, misted)) return;
        // Request 767: a curst falls and does not die of its wounds.
        if (target is Creature { IsImmortal: false, Plot: false } fallen && ForkTemplates.Fall(world, fallen, spellId)) return;
        // 死亡：架势结束（濒死也不再算保持架势）
        if (target is Creature { IsPC: true } stanceDead) OpenWinter.Game.Rules.PrcManeuvers.ClearStances(stanceDead);
        if (target is Creature possessed) world.System<Players.FamiliarPossession>().ReleaseControl(possessed);
        // Request 736-4: cheat death (once a day by its row): a blow that would kill leaves the character one short of it, stable.
        if (target is Creature { IsPC: true } lucky && hp <= DeathThreshold(world, lucky) && ForkLuckFeats.Spend(world, lucky, "cheatdeath"))
        {
            Set(lucky, DeathThreshold(world, lucky) + 1);
            if (before > 0) StartDying(world, lucky);
            world.System<EffectSystem>().Stabilize(lucky);
            return;
        }
        if (target is Creature { IsPC: true } pc && hp > DeathThreshold(world, pc))
        {
            if (before > 0)
            {
                StartDying(world, pc);
                if (ForkConstruct.Inert(world, pc)) world.System<EffectSystem>().Stabilize(pc);   // request 485: inert, not bleeding
                world.After(0, () => world.RunEvent(world.Module, "Mod_OnPlrDying", new EventContext().Set("PlayerDying", pc.Id).Set("Killer", killer)));
                world.Events.Downed(pc, killer);   // 接口 498
            }
            return;
        }
        // A blow that leaves -11 or fewer hit points ends the body as a spectacular death does: it lasts three
        // seconds, not its decay time (nwserver corpse_drops dmgover5..12: -10 lasts 5 s, -11 3 s).
        if (target is Creature { IsDead: false } overkilled && hp <= DeathThreshold(world, overkilled) - 1) overkilled.SpectacularDeath = true;
        Die(world, target, killer, spellId);
    }

    /// <summary>EffectDeath: kills outright unless plot or immortal.</summary>
    /// <summary>
    /// 接口 197: the creature local float OW_DIED_AT, the game time it last died (seconds), so a spell can ask how long it
    /// has been dead (XPH Psionic Revivify, PHB Revivify-like rules). <see cref="DeadRounds"/> reads it.
    /// </summary>
    public const string DiedAt = "OW_DIED_AT";

    /// <summary>Whole rounds (6 seconds) since a dead creature died; -1 for one alive (or with no time of death).</summary>
    public static int DeadRounds(World world, Creature c) =>
        !c.IsDead || !c.Locals.Floats.TryGetValue(DiedAt, out float at) ? -1 : (int)Math.Max(0, Math.Floor((world.GameTime - at) / 6.0));

    public static void Kill(World world, GameObject target, uint killer, bool spectacular = false, int spellId = -1)
    {
        if (IsDead(target) || target.Plot || target is Creature { IsImmortal: true } or Creature { Player.IsAreaLoading: true }) return;
        if (target is not (Creature or Placeable or Door)) return;
        if (target is Creature init)
        {
            CreatureRules.EnsureInit(world, init);
            world.System<Players.FamiliarPossession>().ReleaseControl(init);
        }
        if (target is Creature form && world.System<EffectSystem>().SurvivesDeath(form, DeathThreshold(world, form) - 1)) return;
        if (target is Creature dying) dying.SpectacularDeath = spectacular;
        // A door keeps its hit points (nwserver, parity suite door_bashed: EK_0.now.hp).
        if (target is not Door) Set(target, Math.Min(Current(target), (target is Creature killed ? DeathThreshold(world, killed) : PlayerDeathThreshold) - 1));
        Die(world, target, killer, spellId);
    }

    /// <summary>677 G: int local of the dead: spells.2da row + 1 of the spell or invocation that killed it.</summary>
    public const string KillSpellLocal = "OW_KILL_SPELL";

    /// <summary>677 G: the spell that killed it, or -1. Already set when OnDeath and <see cref="ServerEvents.CreatureDied"/> run.</summary>
    public static int KillingSpell(GameObject o) => o.Locals.Ints.GetValueOrDefault(KillSpellLocal) - 1;

    /// <summary>Marks the object dead and runs its death events (creature OnDeath, module OnPlayerDeath for PCs).</summary>
    public static void Die(World world, GameObject target, uint killer, int spellId = -1)
    {
        if (IsDead(target)) return;
        if (spellId >= 0) target.Locals.Ints[KillSpellLocal] = spellId + 1; else target.Locals.Ints.Remove(KillSpellLocal);
        target.Locals.Ints.Remove(ForkReincarnate.DeathLocal);
        if (target is Creature c)
        {
            c.IsDead = true;
            c.LastKiller = killer;
            c.Locals.Floats[DiedAt] = (float)world.GameTime;   // 接口 197: how long it has been dead
            c.Locals.Touch(DiedAt);
            ForkElemBound.Killed(world, c, killer);   // request 582: Keeper's Fang
            Combat.ForkSoleFoe.Died(world, c, killer);   // request 719
            world.System<Players.FamiliarPossession>().ReleaseControl(c);
            // A creature that dies has at most -11 hit points (a player bled to exactly -10 reads -11 too: dyingfx).
            c.CurrentHitPoints = Math.Min(c.CurrentHitPoints, DeathThreshold(world, c) - 1);
            c.Actions.Clear();
            c.Held = null;   // the death pose is the client's own (ObjectFlags.Dead), not a held script pose
            // A dead player is nobody's attack target: what killed her doesn't follow her to the respawn point.
            if (c.IsPC) world.System<CombatSystem>().StopAttacksOn(c);
            // Death strips effects except unyielding ones (state-changing effects go regardless).
            var k = EffectConstants.Of(world);
            // Native retains standalone beams on corpses. A linked removable buff
            // still removes its whole link, including the beam.
            world.System<EffectSystem>().RemoveOnDeath(c, e => e.Type != k.Beam
                && (e.SubType != k.Unyielding || EffectSystem.IsStateEffect(k, e)));
            // A polymorphed creature changes back as it dies.
            world.System<EffectSystem>().EndPolymorphNow(c);
            ForkForms.RevertOnDeath(world, c);   // request 470 item 4: any fork_form form ends with the creature (PnP)
            world.MarkChanged(c);
            // Native soundsets use slot 18 for the automatic death cry, without chat text.
            WorldObjects.VoiceService.Play(world, c, 18, caption: false);
            var ctx = new EventContext().Set("Killer", killer);
            Inventory.ForkStock.Drop(world, c);
            world.After(0, () =>
            {
                world.RunEvent(c, "ScriptDeath", ctx);
                foreach (var script in ForkTemplates.DeathScripts(world, c)) world.Scripts?.Run(script, c.Id);   // request 719
                LegacyAbilities.CompanionDied(world, c);                                                          // request 718
                // Stock familiar death scripts still need their master for the
                // capped damage penalty. Native detaches the corpse afterward.
                if (c.IsDead && c.AssociateType is AssociateService.Familiar or AssociateService.AnimalCompanion or AssociateService.Summoned
                    && world.Get<Creature>(c.Master) is { } master)
                {
                    ForkCompanionLoss.Mark(world, master, c);
                    AssociateService.Remove(world, master, c);
                }
                if (c.IsPC)
                    world.RunEvent(world.Module, "Mod_OnPlrDeath", new EventContext().Set("PlayerDied", c.Id).Set("Killer", killer));
            });
            // Kill experience and "X killed Y" for the killer's party: worked out now (who is near the body), given after
            // the killing blow's own log lines and after OnDeath (killxp3: GetXP in the victim's OnDeath still reads the
            // old value).
            world.System<KillRewards>().Died(c, killer);
            Combat.HunterOfTheDeadRules.LeaveAura(world, c);
            Combat.ForkDeeds.Died(world, c, killer);
            ForkOwnedMounts.Died(world, c);   // request 705
            ForkSimulacrum.Died(world, c);   // request 708: snow
            ForkRebirth.Died(world, c);   // 接口 354: a bound lich's corpse stays and a new body is due
            Combat.ForkGolems.Died(world, c);   // request 440
            ForkTemplates.TaintDied(world, c);   // request 779
            Combat.ForkAdhesive.Died(world, c);   // request 780
            Died?.Invoke(c, killer);
            world.Events.Died(c, killer);   // 接口 489
            ForkFinalUtterance.Begin(world, c);
            return;
        }
        // A door breaks open and stays a doorway (docs/INTER_AREA_MOVEMENT.md, "Killed doors").
        if (target is Door door)
        {
            WorldObjects.DoorService.Break(world, door, killer);
            Died?.Invoke(target, killer);
            return;
        }
        // Placeables are destroyed after their OnDeath script.
        Died?.Invoke(target, killer);
        world.After(0, () =>
        {
            world.RunEvent(target, "OnDeath", new EventContext().Set("Killer", killer));
            // What a bashed chest held lies where it stood.
            if (target is Placeable { IsDestroyed: false } container) world.System<CorpseSystem>().LeaveRemains(container);
            world.Destroy(target);
        });
    }

    /// <summary>EffectResurrection: brings a dead creature back with 1 hit point.</summary>
    public static void Resurrect(World world, GameObject target)
    {
        if (target is not Creature { IsDead: true } c) return;
        if (ForkAgeSystem.DiedOfAge(c)) { world.Output?.SendMessage(c, ForkAgeSystem.NoRaiseMessage); return; }   // nothing brings back one whose years are done
        ForkSoulBind.Restore(c);   // request 706 item 19: raised (a DM's doing, for a destroyed soul), it has its soul again
        c.IsDead = false;
        c.Locals.Ints.Remove(ForkReincarnate.DeathLocal);
        Combat.ForkDeedTable.Raised(c);   // request 623: a raised player has been raised
        c.SpectacularDeath = false;
        c.CurrentHitPoints = Math.Max(1, Math.Min(c.CurrentHitPoints, 1));
        // A raised player can act again (dying: GetCommandable reads 1 after EffectResurrection), and its death panel
        // closes (dying: no panel after the raise).
        if (c.IsPC) c.Commandable = true;
        Players.DeathPanel.Close(c);
        world.MarkChanged(c);
    }
}
