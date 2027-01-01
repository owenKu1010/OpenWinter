using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>Resolving one attack: rolls, defences, damage, side effects, bookkeeping, events and client feedback.</summary>
public sealed partial class CombatSystem
{
    int RI(string label, int fallback) => Ruleset.Int(_world, label, fallback);
    float RF(string label, float fallback) => Ruleset.Float(_world, label, fallback);
    bool HasFeat(Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(_world, c, feat, ignoreUses: true);

    /// <summary>
    /// Resolves one attack. Order: ammunition, attack roll (natural 1 misses, 20 hits), Epic Dodge,
    /// concealment (Blind-Fight rerolls), Deflect Arrows, parry (with riposte), critical threat and
    /// confirmation, bookkeeping, OnPhysicalAttacked and the damage roll at the swing; then, when the blow lands
    /// (<see cref="Impact"/>, <paramref name="impactDelay"/> seconds later), damage, special attack and on-hit
    /// effects, devastating critical, feedback and cleave / circle kick follow-ups. A round's attacks land
    /// <see cref="ImpactDelay"/> after their swing, as in the original; other callers resolve at once.
    /// </summary>
    public AttackOutcome Resolve(AttackContext a, float swing = 1f, float impactDelay = 0f)
    {
        a.Dice = Dice; // every roll of the attack comes from the system's dice
        var o = new AttackOutcome { Context = a, Swing = swing };
        var att = a.Attacker;
        var t = a.Target;
        var tc = t as Creature;
        var aState = State(att);
        var tState = State(t);
        Counters(aState);
        Counters(tState);
        if (a.Kind == AttackKind.Normal && !a.ViciousStrike) aState.Ready = null;

        if (a.Ranged && !ConsumeAmmo(a))
        {
            o.OutOfAmmo = true;
            OutOfAmmo(att);
            return o;
        }
        if (a.Ranged) a.LivingArrow = TakeLivingArrow(att, a.Weapon, a.Ammo);   // request 243
        // A shot into a grapple strikes one of those in it at random (PHB p.156), unless the shooter is one of them.
        if (a.Ranged && a.Kind == AttackKind.Normal && tc != null && InGrapple(tc) && att is Creature shooter && !GrapplingWith(shooter, tc)
            && ForkClassRules.Pnp(_world) && _world.Pnp(PnpRule.Grapple))
        {
            var tangle = GrapplePartners(tc).Where(p => !p.IsDead && p != shooter).Prepend(tc).ToList();
            if (tangle.Count > 1 && tangle[Dice.Roll(tangle.Count) - 1] is var struck && struck != tc)
            {
                a.Target = t = tc = struck;
                tState = State(t);
                Counters(tState);
            }
        }
        if (a.LivingArrow) Nwnx.NwnxEvent.Begin(_world, LivingArrowEvent, att)?.Add("TARGET", a.Target).Fire();   // request 578 item 1: a living arrow leaves the bow
        // Abilities that go off when the creature attacks (request 207: a dragon's frightful presence).
        if (tc != null) _world.System<ForkOnAttackSystem>().Trigger(att, tc, ForkOnAttackSystem.WhenAttack);
        if (tc != null) ForkConfusion.NoteAttacked(_world, tc, att);
        NoteShieldBash(a);
        o.Animation = a.Animation ?? Animation(a);
        // Native grunts accompany attempts, including misses, without a fixed
        // cooldown. Measurements support approximate rates of 50% melee / 40%
        // ranged, with equal choice of three slots; see docs/VOICES.md.
        if (!att.IsDead)
        {
            int voice = VoiceDice.Roll(a.Ranged ? 15 : 6);
            if (voice <= (a.Ranged ? 6 : 3))
                WorldObjects.VoiceService.Play(_world, att, 11 + (voice - 1) % 3, caption: false);
        }

        a.Modifier += ForkPsiClassRules.Unsteady(_world, att);
        o.AttackBonus = Rules.AttackBonus(a) + ForkRaceFeats.TakeFavor(_world, att, ForkRaceFeats.FavorAttack);
        if (!IsCoupDeGraceTarget(t)) o.AttackBonus += ForkLuck.TakeLuck(_world, att, ForkLuck.Attack);   // request 100: luck declared before the roll
        o.ArmorClass = Rules.ArmorClass(a);
        if (tc != null) CreatureRules.UseUpNextArmor(_world, tc, att);          // request 297
        if (IsCoupDeGraceTarget(t))
            return CoupDeGrace(o, aState, tState);
        // A ward on the target stops the attack before the roll (request 213).
        bool warded = tc != null && (SwallowBlocks(o, tc) || Warded(o, tc));   // a gut's wall (request 231)
        bool RollToHit()
        {
            o.Roll = a.FixedRoll is >= 1 and <= 20 ? a.FixedRoll : Dice.Roll(20);
            // A script's modifier for this natural roll (NWNX_Creature_SetAttackRollOverride) also takes away its
            // automatic hit or miss.
            if (AttackRollOverride(att, o.Roll) is int rollMod) return o.Roll + o.AttackBonus + rollMod >= o.ArmorClass;
            return o.Roll == 20 || (o.Roll != 1 && o.Roll + o.AttackBonus >= o.ArmorClass);
        }
        if (!warded && a.FixedRoll == 0) o.AttackBonus += ForkOnceEffect.TakeAlways(_world, att, ForkOnceBonus.Attack);   // request 642: a bonus used at once
        bool hit = !warded && RollToHit();
        if (!hit && !warded && a.FixedRoll == 0 && (CreatureRules.TakeReroll(_world, att, CreatureRules.RerollAttack)
            || ForkOnceEffect.TakeReroll(_world, att, ForkOnceBonus.Attack))) hit = RollToHit();   // 接口 293
        if (!hit && !warded && a.FixedRoll == 0 && SoulbowRules.TakeLucky(a)) { hit = RollToHit(); o.Feedback.Add("Lucky Arrow"); }
        if (!hit && !warded && a.FixedRoll == 0 && SoulknifeRules.TakeLucky(a)) { hit = RollToHit(); o.Feedback.Add("Lucky Blade"); }
        // A bonus kept for after the roll (request 76): used only when it turns this miss into a hit.
        if (!hit && !warded && o.Roll != 1 && ForkOnceBonus.TakeAfter(_world, att, ForkOnceBonus.Attack, o.ArmorClass - o.Roll - o.AttackBonus) is var after and > 0)
        {
            o.AttackBonus += after;
            hit = true;
        }
        if (!hit && !warded && o.Roll != 1 && ForkOnceEffect.TakeBonus(_world, att, ForkOnceBonus.Attack, o.ArmorClass - o.Roll - o.AttackBonus) is var kept and > 0)
        {
            o.AttackBonus += kept;
            hit = true;
        }

        if (hit && tc != null && !a.TargetDeniedDex && !tState.EpicDodgeUsed && HasFeat(tc, CombatK.FeatEpicDodge))
        {
            tState.EpicDodgeUsed = true;
            o.EpicDodged = true;
            o.Feedback.Add("Epic Dodge");
            hit = false;
        }
        if (hit)
        {
            int pct = Rules.Concealment(a);
            if (pct > 0)
            {
                o.Concealment = pct;
                int r = Dice.Roll(100);
                if (r <= pct && HasFeat(att, CombatK.FeatBlindFight)) r = Dice.Roll(100);
                if (r <= pct) { o.Concealed = true; hit = false; o.Feedback.Add($"Target Concealed: {pct}%"); }
            }
        }
        // Request 719: only its singular enemy's blows reach it.
        if (hit && tc != null && ForkSoleFoe.Blocks(_world, tc, att.Id)) { hit = false; o.Feedback.Add("无法伤及"); }
        // An incorporeal target (request 165): nonmagical weapons pass through, magic ones half the time.
        if (hit && tc != null && ForkIncorporeal.Misses(_world, a, Dice) is { } through) { hit = false; o.Feedback.Add(through); }
        if (hit && ForkRangedWind.Blows(a)) { hit = false; o.Feedback.Add("Wind"); }   // 接口 318: no shot carries through it
        if (hit && !ForkPlaneLayer.Touches(_world, att, t)) hit = false;   // 接口 330: another layer of the plane
        if (hit && tc != null && GuardsMount(tc, o.Roll + o.AttackBonus)) { hit = false; o.Feedback.Add("Mounted Combat"); }
        if (hit && a.Ranged && tc != null && TryDeflect(a, tState)) { o.Deflected = true; hit = false; o.Feedback.Add("Deflect Arrows"); }
        if (hit && OpenWinter.Game.Rules.ForkTimeStop.HeldFrom(t, att)) hit = false;
        if (hit && OpenWinter.Game.Rules.ForkOnceEffect.TakeMiss(_world, t, a.Ranged ? ForkOnceEffect.MissRanged : ForkOnceEffect.MissMelee)) { hit = false; o.Feedback.Add("Foreseen"); }   // 接口 417 item 9
        bool riposte = false;
        if (hit && !a.Ranged && tc != null && TryParry(o, tState, out riposte)) { o.Parried = true; hit = false; o.Feedback.Add("Parried"); }

        // request 630: Psycarnum Blade, spent on this attack hit or miss
        if (SoulknifeRules.IsStrike(a) && OpenWinter.Game.Rules.ForkIncarnum.TakePsiBlade(att) is > 0 and var psiDice && hit)
            (a.ExtraDice ??= new()).Add((psiDice, 6));
        a.Fortified = hit && tc != null && OpenWinter.Game.Rules.ForkConstruct.Fortify(_world, tc) is > 0 and var fortified && Dice.Roll(100) <= fortified;
        if (hit && tc != null && OpenWinter.Game.Combat.ForkClassRules.Pnp(_world))
        {
            if (ForkSneak.Ward(_world, tc, "CRIT") is > 0 and var wc) a.WardCrit = Dice.Roll(100) <= wc;
            if (ForkSneak.Ward(_world, tc, "SNEAK") is > 0 and var ws) a.WardSneak = Dice.Roll(100) <= ws;
        }

        void Crit()
        {
            o.Threat = false; o.ConfirmRoll = 0; o.Critical = false; o.CriticalImmune = false;
            if (!hit || a.NoCritical) return;
            var (threat, _) = Rules.Critical(a);
            if (o.Roll >= threat)
            {
                o.Threat = true;
                // The confirmation roll only has to reach the AC: a natural 1 doesn't fail it in the original.
                o.ConfirmRoll = Dice.Roll(20);
                bool confirmed = o.ConfirmRoll == 20 || AntiPaladinRules.Confirms(a) || o.ConfirmRoll + o.AttackBonus + OpenWinter.Game.Rules.ForkMaterial.CritConfirm(_world, a.Weapon) + OpenWinter.Game.Rules.ForkBonuses.ToBlow(_world, OpenWinter.Game.Rules.ForkBonuses.CritConfirmItem, a) >= o.ArmorClass + (a.Target is Creature wearer ? OpenWinter.Game.Rules.ForkMaterial.CritDefense(_world, wearer) : 0);   // request 581: CritConfirm, CritDefense
                // 接口 219: a confirmation kept for once (Soul of War), used only when this one failed and it can count.
                if (!confirmed && !Rules.IsCriticalImmune(a) && OpenWinter.Game.Rules.ForkOnceEffect.TakeConfirm(_world, att)) confirmed = true;
                // A target immune to critical hits still sees the threat rolled, then "<target> : Immune to Critical
                // Hits." (visual scene difficultypc). Below D&D Hardcore a player isn't critically hit: the threat is
                // rolled and shown, and the blow is an ordinary hit (visual scenes difficulty and difficultyhits).
                if (Rules.IsCriticalImmune(a)) o.CriticalImmune = confirmed && t is Creature;
                else o.Critical = confirmed && !Difficulty.SparesCritical(_world, att, t);
                if (o.Critical && DodgesCritical(o)) o.Critical = false;
            }
        }
        Crit();
        o.Hit = hit;
        if (a.Kind == AttackKind.Normal || a.Kind == AttackKind.Opportunity) ForkHellfire.Shield(_world, a);   // request 624 item 5: a hellfire shield answers a melee attack
        if (a.Kind == AttackKind.Opportunity) o.Feedback.Insert(0, "Attack Of Opportunity");
        else if (a.Kind == AttackKind.Cleave) o.Feedback.Insert(0, "Cleave");
        else if (a.Kind == AttackKind.GreatCleave) o.Feedback.Insert(0, "Great Cleave");
        else if (a.Kind == AttackKind.CircleKick) o.Feedback.Insert(0, "Circle Kick");
        else if (a.Kind == AttackKind.Riposte) o.Feedback.Insert(0, "Riposte");
        else if (a.Kind == AttackKind.Whirlwind) o.Feedback.Insert(0, "Whirlwind Attack");
        // A sneak (or death) attack is announced whenever the situation allows one, hit or miss, as in the original.
        else if (Creature is { } cr && cr.SneakAttackApplies(a, out _, out int deathDice))
        {
            o.Feedback.Insert(0, deathDice > 0 ? "Death Attack" : "Sneak Attack");
            o.SneakSituation = true;
        }
        // A sneak attack on a target immune to it is announced as such when the blow hits (stealthself: a plot dummy).
        if (hit && Creature is { } sr && sr.SneakAttackBlocked(a)) o.SneakImmune = true;
        if (SpecialName(a) is { } special) o.Feedback.Insert(0, special);

        // Bookkeeping before damage so OnDamaged/OnDeath scripts see the attacker.
        double now = _world.Time;
        aState.LastAttack = o;
        aState.LastWeapon = a.Weapon?.Id ?? GameObject.InvalidId;
        aState.LastAttackType = a.SpecialAttack != 0 ? a.SpecialAttack : ModeAttackType(att);
        aState.LastAttackMode = CombatMode(att);
        aState.LastHostile = now;
        tState.LastAttacker = att.Id;
        tState.LastHostile = now;
        Society.SocietyService.SetLastHostileActor(_world, t, att);
        Engage(att, t);
        if (tc != null) Engage(tc, att);
        BreakConcealingEffects(att);
        // OnPhysicalAttacked comes with the swing, before any damage lands (so it fires for a killing blow too).
        TellAttacked(att, t);

        (Creature Target, Action Reroll)? askFate = null;
        if (hit)
        {
            if (o.Critical) o.Feedback.Add("Critical Hit");
            if (!DealsNoDamage(a))
            {
                o.Damage = Rules.Damage(a, o.Critical);
                // Request 100, Fate's Proof: the target, knowing what the blow does, makes the attacker roll it again.
                void FateReroll()
                {
                    hit = RollToHit();
                    Crit();
                    o.Hit = hit;
                    o.Damage = hit ? Rules.Damage(a, o.Critical) : null;
                    if (!o.Critical) o.Feedback.Remove("Critical Hit");
                    else if (!o.Feedback.Contains("Critical Hit")) o.Feedback.Add("Critical Hit");
                    o.Feedback.Add("Fate's Proof");
                    if (o.Damage != null) AddSmiteOnce(o);
                    if (o.Damage is { Sneak: > 0 } && !o.SneakSituation) o.Feedback.Add(o.Damage.DeathAttack ? "Death Attack" : "Sneak Attack");
                }
                if (tc != null && a.FixedRoll == 0 && impactDelay > 0 && ForkLuck.WantsAsk(_world, tc, ForkLuck.FateAttack))
                    askFate = (tc, FateReroll);          // the player is asked after the swing is told (below), the blow held until the answer
                else if (tc != null && a.FixedRoll == 0 && ForkLuck.TakeFate(_world, tc, ForkLuck.FateAttack, o.Damage.Total, att))
                    FateReroll();
                if (o.Damage != null) AddSmiteOnce(o);   // request 211
                if (o.Damage is { Sneak: > 0 } && !o.SneakSituation) o.Feedback.Add(o.Damage.DeathAttack ? "Death Attack" : "Sneak Attack");
            }
        }
        if (o.Critical) o.Devastating = DevastatingCriticalApplies(o);
        AttackEvent(o, ref hit);
        if (impactDelay > 0)
        {
            // The swing is seen now (animation, sounds); the blow lands later.
            o.Pending = true;
            if (askFate is { } fate && o.Damage != null)
            {
                // Request 100: a player with Fate's Proof set to ask (OW_FATE_WHEN 3) is asked what the blow does; the swing is told, and the
                // blow lands, when the answer comes (or after FateAskSeconds: no).
                _world.System<ForkFateAsk>().Ask(fate.Target, att, o.Damage.Total, use =>
                {
                    if (use && ForkLuck.SpendFate(_world, fate.Target, ForkLuck.FateAttack)) fate.Reroll();
                    Report(o);
                    _world.AfterAction(impactDelay, () => Impact(o, hit, riposte));
                });
                return o;
            }
            Report(o);
            _world.AfterAction(impactDelay, () => Impact(o, hit, riposte));
            return o;
        }
        Impact(o, hit, riposte);
        return o;
    }

    /// <summary>
    /// Seconds from a round attack's swing to its damage, measured on nwserver (parity suite combat_hitdelay: the
    /// target's hit points drop and a killing blow's OnDeath runs about this long after OnPhysicalAttacked).
    /// </summary>
    public const float ImpactDelay = 0.55f;

    /// <summary>A ranged hit lands a little later, more so from afar (combat_hitdelay: about 0.68 s at 3 and 8 m, 0.85 s at 16 m).</summary>
    public static float RangedImpactDelay(float distance) => 0.6f + 0.015f * Math.Clamp(distance, 0f, 40f);

    /// <summary>The blow lands: damage and what follows from it (<see cref="Resolve"/>).</summary>
    void Impact(AttackOutcome o, bool hit, bool riposte)
    {
        var a = o.Context;
        var att = a.Attacker;
        var t = a.Target;
        var tc = t as Creature;
        SoulbowRules.Loosed(a, hit);
        if (a.LivingArrow) Nwnx.NwnxEvent.Begin(_world, LivingArrowEndEvent, att)?.Add("TARGET", t).Add("HIT", hit).Fire();   // request 578 item 1: it hit or missed
        if (hit && tc != null && Shatters(a, tc)) hit = false;   // request 777 item 8
        if (hit)
        {
            if (o.Damage != null)
            {
                if (tc != null) { DefensiveRoll(o, tc); ForkRogueClassRules.StandTough(_world, o, tc); }
                if (!o.Damage.Defended) UnarmedAgainstObject(o.Context, o.Damage);
                if (!o.Damage.Defended && tc != null) MaterialWeakness(o.Context, tc, o.Damage);
                if (!ForkBonuses.IgnoresHardness(_world, att, a.Ranged)) ApplyHardness(_world, att, t, o.Damage);   // request 777
                o.Breakdown = new DamageBreakdown();
                // Damage a script set got past the defences already; limited resistances and reductions still spend
                // what they took from the rolled blow.
                if (o.Damage.Defended && o.Damage.Met is { } met)
                    HitPoints.Defend(_world, t, att.Id, met.ByType, met.Power, ignoreReductions: false, a.Ranged, met.Unresisted, o.Breakdown, consume: true, met.Traits);
                ForkDeeds.Blow(a);
                // A merciful mind arrow or weapon, or one made nonlethal (request 237): the damage lands on a cushion of hit points
                // that is taken away again, and what got through counts as nonlethal.
                var soft = tc != null && (SoulbowRules.Merciful(a) || KensaiRules.Merciful(a) || NonlethalWeapon(_world, a)) && !HitPoints.TakesNoDamage(tc) ? tc : null;
                if (soft != null) CreatureRules.EnsureInit(_world, soft);      // its first wound sets its hit points; not onto the cushion
                int before = soft?.CurrentHitPoints ?? 0;
                if (soft != null) soft.CurrentHitPoints = before + MercyCushion;
                OpenWinter.Game.Rules.ForkLuckFeats.Blow = o;   // request 743-3
                o.Dealt = HitPoints.Damage(_world, t, att.Id, o.Damage.ByType, o.Damage.Power, ignoreReductions: false, ranged: a.Ranged, combat: true,
                    unresisted: o.Damage.Unresisted, breakdown: o.Breakdown, defended: o.Damage.Defended, traits: o.Damage.Traits, alreadyNonlethal: soft != null);
                OpenWinter.Game.Rules.ForkLuckFeats.Blow = null;
                if (soft != null)
                {
                    int through = Math.Max(0, before + MercyCushion - soft.CurrentHitPoints);
                    soft.CurrentHitPoints = before;
                    Nonlethal.Add(_world, soft, through);
                    _world.MarkChanged(soft);
                }
                ForkDeeds.Blow(null);
                if (o.Dealt > 0 && tc != null && !tc.IsDead && ForkWeaponMarks.ExtraNonlethal(_world, a) is > 0 and var more) { Nonlethal.Add(_world, tc, more); _world.MarkChanged(tc); }   // request 563 item 7
                o.Killed = HitPoints.IsDead(t);
                ForkWeaponMarks.Vampiric(_world, a, o);   // request 563 item 5
                if (o.Dealt > 0) ForkRaceWords.OnHurt(_world, att, t, o.Critical || o.Damage.Sneak > 0);
                if (o.Dealt > 0 && !a.Ranged && tc != null && att != tc) tc.HurtInMelee(att.Id, _world.Time);
                if (o.Damage.Bleed && o.Dealt > 0 && tc != null && !tc.IsDead) ForkClassRules.StartBleeding(_world, att, tc);
                if (o.Damage.Steal != 0 && tc != null) ForkSpellthief.OnSneakHit(_world, att, tc, o.Damage.Steal);
                if (a.CreatureWeapon && o.Dealt > 0 && tc != null && !tc.IsDead) ForkClassRules.TryGrab(_world, att, tc, a.Dice, a.Weapon);
                // A grab that a weapon's or a bare hand's blow starts (fork_grab Hit; tabletop grapple only).
                else if (!a.Ranged && o.Dealt > 0 && tc != null && !tc.IsDead && GrappleReplaced) ImprovedGrab(att, tc, a.Weapon, GrabHitKind(att, a.Weapon, false));
                HitScripts(o);
                if (o.Hit) ForkCombatFocus.OnHit(_world, att);       // PHB2 combat focus: the first hit of an encounter
                DamageShields(o);
                ForkTwoWeapon.Landed(_world, o);                       // request 272
                OpenWinter.Game.Rules.ForkMaterialMore.Landed(_world, o);   // request 581: stygian ice, thinaun
                // A blow that lands puts the attacker back in combat, even after ClearAllActions(TRUE) took it out
                // between the swing and the blow (nwserver round_idle cut: its idle OnEndCombatRound came 5.85-5.97 s
                // after the blow; none when the blow missed).
                if (o.Dealt > 0 && !att.IsDead)
                {
                    State(att).LastHostile = _world.Time;
                    Engage(att, t);
                }
            }
            SoulknifeHit(o);
            SoulbowHit(o);
            if (!o.Killed && tc != null && !IsNetThrow(a))
            {
                SpecialAttackHit(o);
                if (o.Critical && o.Devastating) DevastatingCritical(o);
                StudiedDeathAttack(o);
                BreachPowerResistance(o);
                KensaiHit(o);
                ManAtArmsHit(o);
                TemplateSpreadHit(o);
                DisruptingHit(o);
            }
            if (o.Killed && !a.Ranged) HunterOfTheDeadRules.TrueDeath(_world, t, att);
        if (o.Killed) OpenWinter.Game.Rules.ForkRelicEffects.CoupDone(_world, att);   // request 651
            if (!HitPoints.IsDead(t)) OnHitProperties(o);
            if (!HitPoints.IsDead(t)) FeatOnHit(o);
            if (!o.Context.Ranged) OpenWinter.Game.Rules.ForkSpellEmitter.Hit(_world, o.Context.Attacker, t,
                o.Context.Weapon == null || o.Context.CreatureWeapon || NaturalWeapons.CountsAs(o.Context.Weapon));   // 735-3
        }
        else if (a.SpecialAttack != 0 || a.SpecialFeat >= 0) SpecialAttackMissed(o);
        Counterattacks(a);   // request 740-8
        SpendNextHit(o);     // request 765

        // Bounded presentation approximation: native nonfatal melee controls voiced
        // 100/152 damaging hits (Wilson 95% 57.94-72.86%). Use 65%, not an asserted
        // exact RNG constant; the three measured pain slots are equally selected.
        // Scripted damage and absorbed hits were silent. Ranged/fatal cases remain
        // separate measurements; see docs/VOICES.md. Never consume combat dice.
        if (!a.Ranged && tc is { IsDead: false, IsDestroyed: false } && o.Dealt > 0
            && VoiceDice.Roll(100) <= 65)
            WorldObjects.VoiceService.Play(_world, tc, 13 + VoiceDice.Roll(3), caption: false);

        o.Landed = true;
        if (o.Hit) ForkAdhesive.Struck(_world, a);   // request 780
        if (o.Hit && o.Dealt > 0 && tc != null) OpenWinter.Game.Rules.ForkRelicEffects.Hurt(_world, tc, att.Id, o.Critical);   // request 598
        OpenWinter.Game.Rules.ForkRelicEffects.Landed(_world, o);
        _world.System<Rules.ForkRollLog>().Attacked(o);   // 689
        Report(o);
        AttackResolved?.Invoke(o);
        if (o.Hit) att.Locals.Ints[ForkOnAttackSystem.LastCritLocal] = o.Critical ? 1 : 0;   // request 707: OW_GetLastHitWasCritical
        if (o.Hit && o.Dealt > 0 && tc is { IsDead: false, IsDestroyed: false } && !HitPoints.IsDead(tc))
            _world.System<ForkOnAttackSystem>().Trigger(att, tc, ForkOnAttackSystem.WhenHit, o.Dealt, o.Critical, HitSlot(att, a), kind: HitKind(att, a));   // request 533b: a touch that hit
        if (o.Hit && !a.Ranged && (a.CreatureWeapon || a.Weapon == null) && tc is { IsDead: false, IsDestroyed: false })
            _world.System<ForkOnAttackSystem>().Trigger(tc, att, ForkOnAttackSystem.WhenStruck, o.Dealt, o.Critical, HitSlot(att, a), kind: HitKind(att, a));   // request 685
        if (o.Hit && (o.Critical || o.CriticalImmune) && tc is { IsDead: false, IsDestroyed: false } && Creature is { } blows)
            _world.System<ForkOnAttackSystem>().Trigger(tc, att, ForkOnAttackSystem.WhenCritStruck, o.Dealt, o.Critical, HitSlot(att, a), blows.PhysicalType(a, blows.Stats(a.Weapon)), o.CriticalImmune, HitKind(att, a));   // request 685
        OpenWinter.Game.Rules.ForkConditions.Attacked(_world, att, o.Context.Target);   // an attack ends a fascination (PnP)
        ForkNextAttack.Spend(_world, att, t);   // bonuses for one attack only (smite, Power Strike), hit or miss
        ForkWeaponMarks.SwiftAndDeadly(_world, att, a, o.Hit);   // 617: both weapons on one target buy a swift 5-foot step
        SpendSmiteOnce(att);
        SwallowCut(o);
        EngulfShare(o);
        ThrownBladeGone(a);

        if (riposte && tc != null && !tc.IsDead && !att.IsDead) Riposte(tc, att);
        if (!hit) PerfectRiposte(o);   // request 238
        if (o.Killed) { if (!ScriptedCleave) Cleave(o); }
        else if (hit && a.Unarmed && a.Kind is AttackKind.Normal) CircleKick(o);
    }

    /// <summary>
    /// Players are attacked normally even when asleep or held, as are NPCs above ruleset.2da
    /// COUP_DE_GRACE_LEVEL_LIMIT (default 4 HD). Against an eligible NPC (condition_actions, helpless.*), a melee or ranged
    /// attack while asleep (EffectSleep) or held (EffectParalyze) kills outright,
    /// leaving it at -11 hit points. Critical-hit and death immunity don't help, no damage is dealt (OnDamaged doesn't
    /// run) but OnPhysicalAttacked does. Stunned, petrified, cutscene-paralysed, knocked down, entangled and dazed
    /// creatures are attacked normally.
    /// </summary>
    public bool IsCoupDeGraceTarget(GameObject t) =>
        t is Creature { IsDead: false, IsPC: false } c && c.TotalLevel <= RI("COUP_DE_GRACE_LEVEL_LIMIT", 4)
        && t.Effects.Any(e => e.Type is NwRules.EffectSleep or NwRules.EffectParalyze);

    AttackOutcome CoupDeGrace(AttackOutcome o, CombatState aState, CombatState tState)
    {
        var a = o.Context;
        var att = a.Attacker;
        var t = a.Target;
        o.Hit = true;
        o.CoupDeGrace = true;
        // The log shows the roll as a natural 20.
        o.Roll = 20;
        o.Feedback.Add(CoupDeGraceText);
        double now = _world.Time;
        aState.LastAttack = o;
        aState.LastWeapon = a.Weapon?.Id ?? GameObject.InvalidId;
        aState.LastAttackType = a.SpecialAttack != 0 ? a.SpecialAttack : ModeAttackType(att);
        aState.LastAttackMode = CombatMode(att);
        aState.LastHostile = now;
        tState.LastAttacker = att.Id;
        tState.LastHostile = now;
        Society.SocietyService.SetLastHostileActor(_world, t, att);
        Engage(att, t);
        if (t is Creature struck) Engage(struck, att);
        BreakConcealingEffects(att);
        TellAttacked(att, t);
        // The original says who was killed (after the experience it gives) before it prints the attack.
        HitPoints.Kill(_world, t, att.Id);
        _world.System<KillRewards>().Flush(t);
        o.Killed = HitPoints.IsDead(t);
        if (o.Killed && !a.Ranged) HunterOfTheDeadRules.TrueDeath(_world, t, att);
        // Floated over the attacker for its player, not written to the chat window (parity/visual scene coupdegrace).
        if (att is { HasPlayer: true } && a.ShowFeedback) _world.Output?.Notify("float-text", att, new { text = "*" + CoupDeGraceText + "*" }, att);
        Report(o);
        AttackResolved?.Invoke(o);
        ThrownBladeGone(a);
        return o;
    }

    /// <summary>dialog.tlk 61630 (floats over the attacker as "*Coup De Grace!*"), 61629 (the log line's label) and 61628.</summary>
    const string CoupDeGraceText = "Coup De Grace!", CoupDeGraceLabel = "Coup De Grace", AutomaticHit = "automatic hit";

    /// <summary>OnPhysicalAttacked (creatures) / OnMeleeAttacked (doors, placeables) for every attack. Fighting back is left to scripts.</summary>
    void TellAttacked(Creature att, GameObject t)
    {
        if (t.IsDestroyed || HitPoints.IsDead(t)) return;
        OpenWinter.Game.Rules.ForkTraces.Attacked(_world, att, t);
        // Before the victim's script, which finds the attacker already an enemy.
        if (t is Creature victim) Society.AttackReputation.Attacked(_world, att, victim);
        _world.RunEvent(t, t is Creature ? "ScriptAttacked" : "OnMeleeAttacked", new EventContext().Set("Attacker", att.Id));
        // A master's associates hear ASSOCIATE_COMMAND_MASTERUNDERATTACK as its attacker swings (nwserver ai_associate:
        // the stock henchman scripts get it in OnConversation for an NPC master too).
        if (t is Creature master && !master.IsDead)
            foreach (var associate in Society.AssociateService.AllAssociates(_world, master).ToList())
                if (associate != att && !associate.IsDead) Society.AssociateService.IssueCommand(_world, master, associate, AssociateCommandMasterUnderAttack);
    }

    const int AssociateCommandMasterUnderAttack = -11;

    /// <summary>
    /// Defensive Roll (feat 223, once a day): a weapon blow that would bring the creature to 0 hit points or below
    /// allows a Reflex save against the damage; made, the blow deals half. Not when it is flat-footed, and not against
    /// scripted damage (nwserver, parity suite combat_extras: rollers fighting someone else lived through the blow,
    /// passive ones and ones hit by EffectDamage died).
    /// </summary>
    void DefensiveRoll(AttackOutcome o, Creature t)
    {
        var d = o.Damage!;
        if (o.Context.TargetDeniedDex || d.Total < HitPoints.Current(t) + CreatureRules.TemporaryHitPoints(t)) return;
        // The Thief-Acrobat's rolls (a fork addition) are a pool of their own, as another class's are.
        int feat = CreatureRules.HasFeat(_world, t, ForkRogueClassRules.FeatRoll) ? ForkRogueClassRules.FeatRoll : CombatK.FeatDefensiveRoll;
        if (!CreatureRules.HasFeat(_world, t, feat)) return;
        CreatureRules.AdjustFeatUses(_world, t, feat, -1);
        if (SavingThrow(t, NwRules.SaveReflex, d.Total, NwRules.SaveTypeAll, o.Context.Attacker) == 0) return;
        foreach (var k in d.ByType.Keys.ToList()) d.ByType[k] /= 2;
        foreach (var k in d.Unresisted.Keys.ToList()) d.Unresisted[k] /= 2;
        o.Feedback.Add("Defensive Roll");
    }

    /// <summary>Disarm attacks deal no damage.</summary>
    bool DealsNoDamage(AttackContext a) => a.SpecialAttack is CombatK.SpecialDisarm or CombatK.SpecialImprovedDisarm || IsNetThrow(a);

    /// <summary>A thrown net: it only entangles, so no damage and none of the extras (sneak and death attacks, devastating criticals) either.</summary>
    bool IsNetThrow(AttackContext a) => a.Thrown && a.Weapon != null && NetWeapon.IsNet(_world, a.Weapon.BaseItem);

    /// <summary>Attacking ends stealth mode (with the swing, measured: stealth_modes), normal invisibility, sanctuary and etherealness.</summary>
    void BreakConcealingEffects(Creature att)
    {
        _world.System<Skills.SkillSystem>().BreakStealth(att);
        if (!att.Effects.Any(IsBroken)) return;
        _world.System<EffectSystem>().RemoveWhere(att, IsBroken);
        static bool IsBroken(Effect e) =>
            (e.Type == CombatK.EffectInvisibility && (e.Ints[0] == CombatK.InvisibilityNormal || e.Ints[0] == 0))
            || e.Type == CombatK.EffectSanctuary || e.Type == CombatK.EffectEthereal;
    }

    /// <summary>Creature local int: its unarmed blows do this many times their damage to doors and placeables, before hardness (2 = double).</summary>
    public const string UnarmedObjectLocal = "OW_UNARMED_OBJECT_TIMES";

    static void UnarmedAgainstObject(AttackContext a, DamageRoll d)
    {
        int times = a.Attacker.Locals.Ints.GetValueOrDefault(UnarmedObjectLocal);
        if (times <= 1 || !a.Unarmed || a.Target is not (Door or Placeable)) return;
        if (a.Attacker.Locals.Ints.GetValueOrDefault(UnarmedObjectFullLocal) == 1 && !a.FullAttack) return;
        foreach (var k in d.ByType.Keys.ToList()) d.ByType[k] *= Math.Min(times, 100);
    }

    /// <summary>Doors and placeables subtract their hardness from each hit.</summary>
    /// <summary>
    /// Vow of Peace (BoED; request 777 item 8): a manufactured weapon that strikes the creature saves (Fortitude, its
    /// wielder's save: an attended item) or falls to pieces on its skin and does nothing. True when it did.
    /// </summary>
    bool Shatters(AttackContext a, Creature struck)
    {
        int dc = ForkBonuses.WeaponShatterDc(_world, struck);
        if (dc <= 0 || a.Attacker == struck || a.Unarmed || a.CreatureWeapon || NaturalWeapons.CountsAs(a.Weapon)) return false;
        var weapon = a.Ranged ? a.Ammo ?? a.Weapon : a.Weapon;
        if (weapon == null || weapon.Plot || weapon.IsDestroyed) return false;
        if (SavingThrow(a.Attacker, NwRules.SaveFort, dc, NwRules.SaveTypeAll, struck) != 0) return false;
        ForkSunder.Destroy(_world, weapon);
        ForkManeuvers.Tell(_world, a.Attacker, "你的武器在碰到对方皮肤时化为碎片。");
        ForkManeuvers.Tell(_world, struck, "打向你的武器化为碎片。");
        return true;
    }

    static void ApplyHardness(World w, Creature attacker, GameObject t, DamageRoll d)
    {
        int hardness = t switch
        {
            Placeable p => p.Hardness,
            Door door => door.Hardness,
            _ => 0,
        };
        if (hardness <= 0) return;
        hardness = ForkBonuses.CutHardness(w, attacker, hardness);   // requests 396 and 774: OW_Grant "HardnessHalf", "HardnessCut"
        foreach (var k in d.ByType.Keys.OrderBy(k => (k & CombatK.PhysicalDamage) != 0 ? 0 : 1).ToList())
        {
            if (hardness <= 0) break;
            int take = Math.Min(hardness, d.ByType[k]);
            d.ByType[k] -= take;
            hardness -= take;
        }
    }

    /// <summary>Deflect Arrows: once per round a creature that sees the shot coming may deflect a ranged hit (Reflex save).</summary>
    bool TryDeflect(AttackContext a, CombatState tState)
    {
        if (a.Target is not Creature tc || a.TargetDeniedDex || !HasFeat(tc, CombatK.FeatDeflectArrows) || !CanAttack(tc, defending: true)) return false;
        if (tState.Deflections > 0) return false;
        tState.Deflections++;
        return SavingThrow(tc, NwRules.SaveReflex, RI("DEFLECT_ARROWS_DC", 20), NwRules.SaveTypeAll, a.Attacker) != 0;
    }

    /// <summary>
    /// Parry mode: up to one parry per attack the defender would have this round; Parry check against the attack
    /// total; Improved Parry's bonus is part of the Parry rank (nwnx_skillranks). Beating it by PARRY_RIPOSTE_DIFFERENCE
    /// earns an immediate riposte.
    /// </summary>
    bool TryParry(AttackOutcome o, CombatState tState, out bool riposte)
    {
        riposte = false;
        var a = o.Context;
        if (a.Target is not Creature tc || !tc.ActionModes.Contains(CombatK.ModeParry) || a.TargetDeniedDex || !CanAttack(tc, defending: true)) return false;
        bool parryAll = tc.Overrides?.ParryAllAttacks == true || OverrideSystem.ParryAllAttacks || Nwnx.Plugins.NwnxTweaks.Of(_world).ParryAllAttacks;
        if (!parryAll && tState.Parries >= Math.Max(1, CreatureRules.AttacksPerRound(_world, tc))) return false;
        tState.Parries++;
        int parry = Dice.Roll(20) + CreatureRules.SkillRank(_world, tc, CombatK.SkillParry);
        int total = o.Roll + o.AttackBonus;
        if (parry < total) return false;
        riposte = parry - total >= RI("PARRY_RIPOSTE_DIFFERENCE", 10);
        return true;
    }

    CreatureOverrideSystem? _overrideSystem;
    CreatureOverrideSystem OverrideSystem => _overrideSystem ??= _world.System<CreatureOverrideSystem>();

    /// <summary>The attacker's (else every creature's) modifier for a natural attack roll, or null for none.</summary>
    int? AttackRollOverride(Creature attacker, int roll)
    {
        if (attacker.Overrides is { } o && o.AttackRollOverride.TryGetValue(roll, out int m)) return m;
        var all = OverrideSystem.AttackRollOverride;
        return all.Count > 0 && all.TryGetValue(roll, out m) ? m : null;
    }

    void Riposte(Creature defender, Creature attacker)
    {
        if (Distance2(defender, attacker) > MeleeReach(defender, attacker) || Creature is not { } r) return;
        var main = ForkWeapons.MeleeInHand(_world, r, defender, out bool armed);
        if (!armed || InsideReach(defender, attacker, main)) return;
        var a = Rules.Context(defender, attacker, OpportunityWeapon(r, defender), false, Dice);
        a.Kind = AttackKind.Riposte;
        Resolve(a);
    }

    /// <summary>Cleave: a melee kill earns one free attack on another adjacent enemy per round (Great Cleave: no limit).</summary>
    void Cleave(AttackOutcome o)
    {
        var a = o.Context;
        if (a.Ranged) return;
        var att = a.Attacker;
        bool great = HasFeat(att, CombatK.FeatGreatCleave);
        if (!great && !HasFeat(att, CombatK.FeatCleave)) return;
        var s = State(att);
        if (!great && s.Cleaves >= RI("NUM_CLEAVE_ATTACKS", 1) + SoulknifeRules.ExtraCleaves(_world, att) + KensaiRules.ExtraCleaves(_world, att)) return;
        var next = NearestEnemy(att, a.Target, (c, t) => MeleeReach(c, t));
        if (next == null) return;
        s.Cleaves++;
        var ca = Rules.Context(att, next, a.Weapon, a.OffHand, Dice);
        ca.Penalty = a.Penalty;
        ca.Secondary = a.Secondary;
        ca.Kind = great ? AttackKind.GreatCleave : AttackKind.Cleave;
        Resolve(ca, o.Swing);
    }

    /// <summary>Circle Kick: an unarmed hit earns one extra unarmed attack per round on another adjacent enemy.</summary>
    void CircleKick(AttackOutcome o)
    {
        var a = o.Context;
        var att = a.Attacker;
        if (!HasFeat(att, CombatK.FeatCircleKick)) return;
        var s = State(att);
        if (s.CircleKicks >= RI("NUM_CIRCLE_KICK_ATTACKS", 1)) return;
        var next = NearestEnemy(att, a.Target, (c, t) => MeleeReach(c, t));
        if (next == null) return;
        s.CircleKicks++;
        var ka = Rules.Context(att, next, a.Weapon, false, Dice);   // bare, or PRC8's unarmed strike
        ka.Kind = AttackKind.CircleKick;
        Resolve(ka, o.Swing);
    }

    /// <summary>The closest living enemy of <paramref name="c"/> within reach, other than <paramref name="except"/>.</summary>
    Creature? NearestEnemy(Creature c, GameObject? except, Func<Creature, GameObject, float> reach)
    {
        if (c.Area == null) return null;
        Creature? best = null;
        float bestDist = float.MaxValue;
        foreach (var obj in c.Area.Objects)
        {
            if (obj is not Creature o || o == c || o == except || o.IsDead || o.IsDestroyed) continue;
            if (!_world.Factions.IsEnemyOf(c, o)) continue;
            float d = Distance2(c, o);
            if (d <= reach(c, o) && d < bestDist) { best = o; bestDist = d; }
        }
        return best;
    }

    /// <summary>
    /// Whether a critical hit brings a devastating critical: the attacker has the feat for the weapon and the
    /// devastating critical event script (NWNX_Weapon), told as the attack is swung, doesn't bypass it. As on nwserver
    /// (parity suite nwnx_weapon): the script runs for every such critical hit, before the attack event, which then
    /// reads attack result 10.
    /// </summary>
    /// <summary>
    /// Dodge Critical (the feat labelled ZH_DodgeCritical, uses per day): a Reflex save against 20 + the weapon's
    /// enhancement turns a confirmed critical hit into an ordinary one. Only while aware of the attacker and not
    /// flat-footed; the attempt spends a use. Taken automatically on the first critical hit.
    /// </summary>
    bool DodgesCritical(AttackOutcome o)
    {
        var a = o.Context;
        if (Creature is not { } r || a.Target is not Creature tc || a.FlatFooted || a.AttackerUnseen) return false;
        int feat = r.FeatByLabel("ZH_DodgeCritical");
        if (feat < 0 || !CreatureRules.HasFeat(_world, tc, feat)) return false;
        CreatureRules.AdjustFeatUses(_world, tc, feat, -1);
        if (SavingThrow(tc, NwRules.SaveReflex, 20 + Math.Max(0, r.Enhancement(a)), NwRules.SaveTypeAll, a.Attacker) == 0) return false;
        o.Feedback.Add("Critical Dodged");
        return true;
    }

    /// <summary>
    /// A studied death attack. The module's study script sets, on the attacker, OW_DSTUDY_TARGET (object), OW_DSTUDY_DC
    /// and, once the study is complete and while it lasts, OW_DSTUDY_READY = 1. A melee sneak attack on that target
    /// then forces a Fortitude save or death, and the study is used up either way.
    /// </summary>
    void StudiedDeathAttack(AttackOutcome o)
    {
        var a = o.Context;
        var locals = a.Attacker.Locals;
        if (locals.Ints.GetValueOrDefault("OW_DSTUDY_READY") == 0 || a.Ranged || o.Damage is not { Sneak: > 0 }
            || a.Target is not Creature tc || locals.Objects.GetValueOrDefault("OW_DSTUDY_TARGET") != tc.Id) return;
        locals.Ints.Remove("OW_DSTUDY_READY");
        locals.Objects.Remove("OW_DSTUDY_TARGET");
        if (SavingThrow(tc, NwRules.SaveFort, locals.Ints.GetValueOrDefault("OW_DSTUDY_DC"), NwRules.SaveTypeAll, a.Attacker) != 0) return;
        o.Feedback.Add("Death Attack");
        ApplyEffect(MakeEffect("DEATH", a.Attacker, 1, 1), tc, 0);
        o.Killed = HitPoints.IsDead(tc);
    }

    /// <summary>
    /// Each such hit takes 1 from the target's spell (power) resistance. The hits add up, and each point comes back
    /// twelve game hours after the hit that took it.
    /// </summary>
    void BreachPowerResistance(AttackOutcome o)
    {
        var a = o.Context;
        if (o.Killed || a.Target is not Creature tc || !ForkClassRules.BreachesResistance(_world, a.Attacker, a.Ranged, a.Distance)) return;
        // One effect that grows: everything comes back at once, twelve hours after the last hit.
        int worn = tc.Effects.Where(x => x.Tag == "ZH_BreachPR").Sum(x => x.Ints[0]);
        _world.System<EffectSystem>().RemoveWhere(tc, x => x.Tag == "ZH_BreachPR");
        var e = MakeEffect("SPELL_RESISTANCE_DECREASE", a.Attacker, worn + 1);
        e.Tag = "ZH_BreachPR";
        ApplyEffect(e, tc, 12 * _world.Clock.HourMs / 1000f);
    }

    bool DevastatingCriticalApplies(AttackOutcome o)
    {
        var a = o.Context;
        if (Creature is not { } r || a.Target is not Objects.Creature) return false;
        if (!r.HasWeaponFeat(a.Attacker, r.Stats(a.Weapon), WeaponFeat.DevastatingCritical)) return false;
        return !Nwnx.Plugins.WeaponPlugin.RunDevastatingCriticalEvent(_world, a.Attacker, a.Weapon, a.Target, o.Damage?.Total ?? 0);
    }

    /// <summary>Devastating Critical: a critical hit with the weapon forces a Fortitude save (10 + half HD + Str) or death.</summary>
    void DevastatingCritical(AttackOutcome o)
    {
        var a = o.Context;
        if (a.Target is not Creature tc) return;
        int dc = RI("DEVASTATING_CRITICAL_BASE_DC", 10) + a.Attacker.TotalLevel / 2 + CreatureRules.AbilityModifier(_world, a.Attacker, NwRules.AbilityStr);
        if (SavingThrow(tc, NwRules.SaveFort, dc, NwRules.SaveTypeAll, a.Attacker) == 0)
        {
            o.Feedback.Add("Devastating Critical");
            ApplyEffect(MakeEffect("DEATH", a.Attacker, 1, 1), tc, 0);
            o.Killed = HitPoints.IsDead(tc);
        }
    }

    /// <summary>A deterministic saving throw on the combat dice: 0 failed, 1 succeeded, 2 immune.</summary>
    public int SavingThrow(GameObject target, int save, int dc, int saveType, GameObject? versus)
    {
        if (target is Creature c)
        {
            int imm = CreatureRules.ImmunityForSaveType(saveType);
            if (imm > 0 && CreatureRules.IsImmune(_world, c, imm, versus)) return 2;
        }
        int bonus = CreatureRules.SavingThrow(_world, target, save, saveType, versus) + HunterOfTheDeadRules.SaveBonus(_world, target, versus);   // versus: the source of the save (a trap, a hazard, an enemy)
        int roll = Dice.Roll(20);
        bool made = roll == 20 || (roll != 1 && roll + bonus >= dc);
        _world.System<Rules.ForkRollLog>().Saved(target, versus, save, roll, bonus, dc, made);   // 689
        if (target is Creature spent) CreatureRules.UseUpNextSave(_world, spent);   // request 768
        return made ? 1 : 0;
    }

    /// <summary>A skill check on the combat dice (d20 + rank against a DC).</summary>
    public bool SkillCheck(Creature c, int skill, int dc) => Dice.Roll(20) + Math.Max(0, CreatureRules.SkillRank(_world, c, skill)) >= dc;

    Effect MakeEffect(string type, GameObject creator, params int[] ints)
    {
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Extraordinary, Creator = creator.Id };
        for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
        return e;
    }

    /// <summary>Applies an effect: instant when <paramref name="seconds"/> is 0, permanent when negative, else temporary.</summary>
    void ApplyEffect(Effect e, GameObject target, float seconds)
    {
        var k = EffectConstants.Of(_world);
        int duration = seconds == 0 ? k.Instant : seconds < 0 ? k.Permanent : k.Temporary;
        _world.System<EffectSystem>().Apply(e, duration, target, Math.Max(0, seconds));
    }

    // ------------------------------------------------------------------ modes

    /// <summary>COMBAT_MODE_* of the creature's current action mode (GetLastAttackMode).</summary>
    public static int CombatMode(Creature c)
    {
        var m = c.ActionModes;
        if (m.Contains(CombatK.ModeParry)) return CombatK.CombatModeParry;
        if (m.Contains(CombatK.ModeImprovedPowerAttack)) return CombatK.CombatModeImprovedPowerAttack;
        if (m.Contains(CombatK.ModePowerAttack)) return CombatK.CombatModePowerAttack;
        if (m.Contains(CombatK.ModeFlurry)) return CombatK.CombatModeFlurry;
        if (m.Contains(CombatK.ModeRapidShot)) return CombatK.CombatModeRapidShot;
        if (m.Contains(CombatK.ModeImprovedExpertise)) return CombatK.CombatModeImprovedExpertise;
        if (m.Contains(CombatK.ModeExpertise)) return CombatK.CombatModeExpertise;
        if (m.Contains(CombatK.ModeDefensiveCast)) return CombatK.CombatModeDefensiveCasting;
        if (m.Contains(CombatK.ModeDirtyFighting)) return CombatK.CombatModeDirtyFighting;
        return CombatK.CombatModeNone;
    }

    int ModeAttackType(Creature c)
    {
        if (Creature is not { } r) return 0;
        var main = r.Weapons(c).Main;
        if (r.FlurryActive(c, main)) return CombatK.SpecialFlurry;
        if (r.RapidShotActive(c, main)) return CombatK.SpecialRapidShot;
        return 0;
    }

    // ------------------------------------------------------------------ feedback

    string Name(GameObject o)
    {
        var n = o.DisplayName(_world.Resources.Talk);
        return n.Length > 0 ? n : o.Tag;
    }

    const string CannotDamage = "You cannot damage your target with your currently equipped weapon!";
    /// <summary>The original's lines for a confirmed threat or a sneak attack on a target immune to it.</summary>
    const string ImmuneCriticals = "Immune to Critical Hits.", ImmuneSneak = "Immune to Sneak Attacks.";

    internal static string DamageTypeName(int bit) => bit switch
    {
        1 or 2 or 4 => "Physical",
        8 => "Magical",
        16 => "Acid",
        32 => "Cold",
        64 => "Divine",
        128 => "Electrical",
        256 => "Fire",
        512 => "Negative",
        1024 => "Positive",
        2048 => "Sonic",
        _ => "Physical",
    };

    /// <summary>The combat log lines for an attack, as the original prints them.</summary>
    public List<string> LogLines(AttackOutcome o) => TaggedLogLines(o).Select(l => l.Text).ToList();

    /// <summary>
    /// The combat log lines with their kinds (<see cref="FeedbackKind"/>): the attack roll, the damage dealt, notes on
    /// either, and the "cannot damage" message.
    /// </summary>
    public List<(string Text, int Kind)> TaggedLogLines(AttackOutcome o)
    {
        var a = o.Context;
        var lines = new List<(string Text, int Kind)>();
        if (o.OutOfAmmo) return lines;
        if (o.EpicDodged)
        {
            lines.Add(($"{Name(a.Target)} : Epic Dodge : Attack evaded", FeedbackKind.Adjective));
            return lines;
        }
        if (o.CoupDeGrace)
        {
            // parity/visual scene coupdegrace: "Coup De Grace : Aluvian Darkstar attacks Bandit : *automatic hit* : (20 + 0 = 20)".
            lines.Add(($"{CoupDeGraceLabel} : {Name(a.Attacker)} attacks {Name(a.Target)} : *{AutomaticHit}* : ({o.Roll} + {o.AttackBonus} = {o.Roll + o.AttackBonus})", FeedbackKind.Attack));
            return lines;
        }
        string prefix = o.Feedback.Count > 0 && (a.Kind != AttackKind.Normal || a.SpecialAttack != 0 || a.SpecialFeat >= 0 || o.SneakSituation) ? o.Feedback[0] + " : " : "";
        string result = o.Concealed ? $"*target concealed: {o.Concealment}%*"
            : o.Parried ? "*parried*"
            : o.Deflected ? "*deflected*"
            : o.EpicDodged ? "*epic dodge*"
            : o.Critical ? "*critical hit*"
            : o.Hit ? "*hit*" : "*miss*";
        // A negative attack bonus prints as a subtraction ("(9 - 5 = 4)": visual scene difficultypc).
        string bonus = o.AttackBonus < 0 ? $"- {-o.AttackBonus}" : $"+ {o.AttackBonus}";
        string roll = $"({o.Roll} {bonus} = {o.Roll + o.AttackBonus}";
        if (o.Threat) roll += $" : Threat Roll: {o.ConfirmRoll} {bonus} = {o.ConfirmRoll + o.AttackBonus}";
        roll += ")";
        lines.Add(($"{prefix}{Name(a.Attacker)} attacks {Name(a.Target)} : {result} : {roll}", FeedbackKind.Attack));
        if (o.Damage == null || o.Breakdown is not { } b) return lines;
        string who = Name(a.Attacker), whom = Name(a.Target);
        // As the original prints it: the damage that got through (every type the hit carried, 0 where it was all
        // taken), then what the target's defences took; a plot target takes 0 physical.
        if (b.Plot)
        {
            lines.Add(($"{who} damages {whom}: 0 (0 Physical)", FeedbackKind.ComplexDamage));
            if (o.CriticalImmune) lines.Add(($"{whom} : {ImmuneCriticals}", FeedbackKind.Adjective));
            if (o.SneakImmune) lines.Add(($"{whom} : {ImmuneSneak}", FeedbackKind.Adjective));
            lines.Add((CannotDamage, FeedbackKind.Message));
            return lines;
        }
        int total = b.Dealt.Values.Sum();
        if (total > 0)
        {
            var parts = b.Dealt.OrderBy(kv => (kv.Key & CombatK.PhysicalDamage) != 0 ? 0 : kv.Key)
                .GroupBy(kv => DamageTypeName(kv.Key)).Select(g => $"{g.Sum(kv => kv.Value)} {g.Key}");
            lines.Add(($"{who} damages {whom}: {total} ({string.Join(" ", parts)})", FeedbackKind.ComplexDamage));
        }
        if (o.CriticalImmune) lines.Add(($"{whom} : {ImmuneCriticals}", FeedbackKind.Adjective));
        if (o.SneakImmune) lines.Add(($"{whom} : {ImmuneSneak}", FeedbackKind.Adjective));
        if (b.Reduction > 0) lines.Add(($"{whom} : Damage Reduction absorbs {b.Reduction} damage", FeedbackKind.Adjective));
        if (b.Resistance > 0) lines.Add(($"{whom} : Damage Resistance absorbs {b.Resistance} damage", FeedbackKind.Adjective));
        foreach (var g in b.Immunity.GroupBy(kv => DamageTypeName(kv.Key)))
            lines.Add(($"{whom} : Damage Immunity absorbs {g.Sum(kv => kv.Value)} point(s) of {g.Key}", FeedbackKind.Adjective));
        if (total <= 0) lines.Add((CannotDamage, FeedbackKind.Message));
        return lines;
    }

    /// <summary>
    /// Tells clients about an attack: the <c>attack</c> notify (swing animation, sounds, outcome) and the combat log
    /// lines. An attack whose blow lands later sends <c>attack</c> at the swing (marked pending, without damage or
    /// log lines) and <c>attack-impact</c>, with the same fields and the log, when it lands.
    /// </summary>
    void Report(AttackOutcome o)
    {
        var a = o.Context;
        bool swingOnly = o.Pending && !o.Landed;
        var tagged = swingOnly ? new List<(string Text, int Kind)>() : TaggedLogLines(o);
        var log = tagged.Select(l => l.Text).ToList();
        _world.Output?.Notify(o.Pending && o.Landed ? "attack-impact" : "attack", a.Attacker, new
        {
            pending = swingOnly,
            attacker = a.Attacker.Id, target = a.Target.Id, hit = o.Hit, critical = o.Critical, roll = o.Roll,
            ab = o.AttackBonus, ac = o.ArmorClass, damage = o.Damage?.Total ?? 0, ranged = a.Ranged, animation = o.Animation,
            dealt = o.Dealt,
            damageByType = o.Damage?.ByType.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value) ?? new Dictionary<string, int>(),
            power = o.Damage?.Power ?? 0,
            threat = o.Threat, confirmRoll = o.ConfirmRoll,
            concealment = o.Concealment, concealed = o.Concealed,
            parried = o.Parried, deflected = o.Deflected, epicDodge = o.EpicDodged,
            sneak = o.Damage?.Sneak ?? 0, deathAttack = o.Damage?.DeathAttack ?? false,
            killed = o.Killed, coupDeGrace = o.CoupDeGrace, offHand = a.OffHand, weapon = a.Weapon?.Id ?? GameObject.InvalidId,
            kind = a.Kind.ToString().ToLowerInvariant(), attackType = a.SpecialAttack, swing = o.Swing,
            feedback = o.Feedback, log,
            // Request 744: what the attack bonus is made of, and which rules decided it.
            parts = swingOnly || !a.Attacker.HasPlayer && a.Target is not Creature { HasPlayer: true } ? null : OpenWinter.Game.Rules.ForkStatBreakdown.AttackLines(_world, a),
            pnp = ForkClassRules.Pnp(_world),
            sounds = AttackSounds(o),
        });
        if (!a.ShowFeedback || swingOnly) return;
        // The players involved see the lines, and so does every other player near the target (a party member, a
        // bystander, the master of an associate that attacks or is attacked).
        var attackerPlayer = Society.AssociateService.PlayerMaster(_world, a.Attacker);
        foreach (var who in Society.AssociateService.AttackFeedbackPlayers(_world, a.Attacker, a.Target))
            foreach (var (line, kind) in tagged)
                if (line != CannotDamage || who == attackerPlayer) _world.Output?.SendFeedback(who, line, kind);
    }

    /// <summary>
    /// Swing animation (<see cref="WeaponStances"/>): ranged shots and throws; for a non-humanoid creature model
    /// its creature set's ccloseh or ca1 swing by the distance to the target; else the stance's slashes and stabs
    /// weighted by baseitems %AnimSlash*, or the off-hand slash.
    /// </summary>
    string Animation(AttackContext a)
    {
        if (a.Kind == AttackKind.Whirlwind) return "whirlwind";
        var stance = StanceOf(a.Attacker);
        if (a.Ranged && a.Weapon is { } held && ForkWeaponRange.OneHanded(_world, held.BaseItem)
            && a.Attacker.Equipment.GetValueOrDefault(EquipSlot.LeftHand) == held) return WeaponStances.Dual + "slasho";
        if (a.Ranged) return stance.Shot.Length > 0 ? stance.Shot : a.Thrown ? "throwr" : "bowshot";
        var baseItems = _world.Resources.TwoDA("baseitems");
        int roll = Random.Shared.Next(1 << 20);
        var app = _world.Resources.TwoDA("appearance");
        int row = a.Attacker.AppearanceType;
        if (WeaponStances.CreatureSet(app.Get(row, "MODELTYPE")))
            return WeaponStances.CreatureSwing(baseItems, a.Weapon?.BaseItem ?? -1, roll, Distance2(a.Attacker, a.Target),
                app.GetFloat(row, "PREFATCKDIST", 1.0f));
        if (a.OffHand) return stance.Prefix + "slasho";
        return WeaponStances.Swing(stance, baseItems, a.Weapon?.BaseItem ?? -1, roll);
    }

    /// <summary>The stance a creature's held items give it (for creatures, from their equipped hands).</summary>
    public WeaponStances.Stance StanceOf(Creature c)
    {
        int Base(int slot) => c.Equipment.GetValueOrDefault(slot) is { } item ? item.BaseItem : -1;
        return WeaponStances.For(_world.Resources.TwoDA("baseitems"), c.WieldSize, Base(EquipSlot.RightHand), Base(EquipSlot.LeftHand),
            monkeyGrip: TwoHandedWeapons.UsesMonkeyGrip(_world, c), oneHandShooter: row => ForkWeaponRange.OneHanded(_world, row),
            gun: row => ForkGunFx.Find(_world.Resources.TwoDA(ForkGunFx.Table), row,   // request 631
                c.Equipment.GetValueOrDefault(EquipSlot.RightHand) is { } held ? OpenWinter.Game.Rules.ForkWeaponKind.Row(_world, held) : -1));
    }

    /// <summary>Request 780: what struck, as <see cref="ForkOnAttackSystem.KindLocal"/> says: the natural weapon's kind word, bite, claw, natural, unarmed or weapon.</summary>
    static string HitKind(Creature c, AttackContext a)
    {
        if (a.Weapon?.Locals.Strings.GetValueOrDefault(ForkTemplates.HitKindLocal) is { Length: > 0 } own) return own.ToLowerInvariant();
        if (!a.CreatureWeapon && !NaturalWeapons.CountsAs(a.Weapon)) return a.Unarmed ? "unarmed" : "weapon";
        bool bite = ForkTemplates.SpreadHitMatches("bite", a.Weapon, true, c), claw = ForkTemplates.SpreadHitMatches("claw", a.Weapon, true, c);
        return bite == claw ? "natural" : bite ? "bite" : "claw";
    }

    /// <summary>Request 557-1: which weapon struck, as <see cref="ForkOnAttackSystem.SlotLocal"/> says: 1 main hand, 2 off hand, 3 and up its natural weapons in order.</summary>
    int HitSlot(Creature c, AttackContext a)
    {
        if (a.OffHand) return 2;
        if (!a.CreatureWeapon || a.Weapon == null) return 1;
        int n = 0;
        foreach (var item in c.Equipment.OrderBy(p => p.Key).Select(p => p.Value))
        {
            if (item == a.Weapon) return 3 + n;
            if (Creature?.Stats(item).Creature == true) n++;
        }
        return 3;
    }
}
