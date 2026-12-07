using OpenWinter.Game.Inventory;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Casting a spell (ActionCastSpellAtObject/Location, fake casts, feat spells, item spell properties):
/// pick the slot, walk into range (spells.2da Range), face the target, conjure (ConjTime, ConjAnim and
/// Conj* visuals), cast (CastTime, CastAnim and Cast* visuals, projectile), then run the impact script.
/// Each hit taken while conjuring needs a Concentration check (DC 10 + damage + spell level; failing stops the
/// cast without using the copy being cast up, but costs a plain copy from the previous committed cast's class); defensive casting
/// needs DC 15 + spell level at the end of conjuring, even away from enemies; arcane classes roll arcane spell failure for somatic spells.
/// The slot is spent when conjuring ends, or when the spell is lost (failed, countered, entangled, defensive casting).
/// Recovery and eligibility for the next cast/attack are separate. Script instant casts bypass both.
/// </summary>
public sealed partial class CastSpellAction : GameAction
{
    public const string FallenMessage = "You have lost this class's powers: the spell fails.";

    /// <summary>瞬发（超魔位 8）是迅捷动作，其余施法是标准动作。</summary>
    public int TurnCostOverride;
    public override int TurnCost => TurnCostOverride != 0 ? TurnCostOverride : 1;
    public int Spell = -1;
    public uint Target = GameObject.InvalidId;
    public Location TargetLocation = Location.Invalid;
    /// <summary>METAMAGIC_* (255 = any).</summary>
    public int MetaMagic = SpellSlots.MetaAny;
    public bool Cheat, Instant, Fake, Spontaneous;
    /// <summary>
    /// The cheat console's own casts (request 687): nothing a casting needs or may be refused for is asked — components, focus,
    /// payment, voice, the plane's magic, whatever disturbs casting. A script's cheat cast (<see cref="Cheat"/>) is not this.
    /// </summary>
    public bool Free;
    /// <summary>
    /// A spell-like ability that no feat or slot stands for (an item's legacy ability, request 694): nothing is asked for it as for a
    /// spell, and its metamagic is <see cref="SlotlessMeta"/>. Set together with <see cref="Cheat"/> and <see cref="CasterLevel"/>.
    /// </summary>
    public bool SpellLikeAbility;
    /// <summary>The release step of a PRC spellbook cast: instant, and left out of the player's action queue display.</summary>
    public bool BookRelease;
    const int CheatCasterLevel = 10;
    public int DomainLevel;
    /// <summary>PROJECTILE_PATH_TYPE_* override (0 = spells.2da).</summary>
    public int ProjectilePathType;
    /// <summary>CLASS_TYPE_* to cast as; -1 any class (then spell-like abilities); 255 spell-like abilities only.</summary>
    public int Class = -1;
    /// <summary>Feat the spell comes from (ActionUseFeat): no slot is spent and GetSpellFeatId reports it.</summary>
    public int FeatId = -1;
    /// <summary>The player cast it from the spellbook or quickbar (cast-spell request), not a script.</summary>
    public bool FromPlayer;
    /// <summary>One of the polymorphed player's form abilities (polymorph.2da SPELL1-3) from the radial: no slot.</summary>
    public bool FormAbility;
    /// <summary>Targets the caster picked beyond the first (<see cref="Rules.ForkCastTargets"/>); null: none named.</summary>
    public List<uint>? ExtraTargets;
    /// <summary>Caster level for slotless casts (feat spells), or -1 to work it out.</summary>
    public int CasterLevel = -1;
    /// <summary>
    /// A script's copy of a spell (接口 259, <see cref="Rules.ForkCastAs"/>): slotless, costs nothing, as if cast from
    /// <see cref="CopyClass"/>'s list (invalid: none) at <see cref="CopyLevel"/> (-1: that list's level, else innate).
    /// </summary>
    public bool Copy;
    public int CopyClass = NwRules.ClassInvalid, CopyLevel = -1;
    /// <summary>Item whose cast-spell property is being used (ActionUseItemOnObject/AtLocation).</summary>
    public uint ItemId = GameObject.InvalidId;
    public ItemProperty? ItemProperty;
    public bool DecrementCharges = true;
    /// <summary>ACTION_* reported by GetCurrentAction (ACTION_CASTSPELL, ACTION_ITEMCASTSPELL).</summary>
    public int Type = 4;
    public override int ActionType => Type;

    enum Phase { Start, Approach, Conjure, Cast, Recover }
    Phase _phase;
    float _timer, _round, _sinceConjure, _flight;
    MoveAction? _move;
    SpellSlot? _slot;
    /// <summary>Cast through a spell stalk (Rules.ForkBeholder): a free action with no casting time that still draws attacks of opportunity.</summary>
    bool _stalk;
    /// <summary>Run outside the action queue (a stalk's free-action cast): it doesn't walk into range or wait for the next round.</summary>
    public bool AtOnce;
    /// <summary>Cast by a polymorphed NPC: the slot isn't spent.</summary>
    bool _polymorphFree;
    SpellCastInfo? _info;
    /// <summary>Damage each hit dealt since the last step (<see cref="TookDamage"/>), checked one by one.</summary>
    List<int>? _hits;
    bool _startingConjure;
    bool _spent, _released, _cancelledReleasePending, _potion, _timedSpell, _potionReady, _scroll, _itemCadence;
    float _conjureSeconds, _initialConjureLifetime;
    bool _selfConjureLifetime, _waitingReady;
    long _presentationId;

    const int EntangledConcentrationDC = 15;
    const int SkillConcentration = 1, ActionModeDefensiveCast = 10, FeatCombatCasting = 7, FeatEpicImprovedCombatCasting = 696;

    bool IsItem => ItemId != GameObject.InvalidId;
    /// <summary>A spell cast from a slot (or a spell a Spellthief stole, whose components it needs as well), not an ability.</summary>
    bool UsesSlot => _slot != null ? _slot.Kind != SlotKind.Ability : StolenId > 0 && !StolenAbility;

    /// <summary>The spell context this cast will run with (null until conjuring starts).</summary>
    public SpellCastInfo? Info => _info;

    public override ActionStatus Step(World world, GameObject owner, float dt)
    {
        if (_phase >= Phase.Conjure)
        {
            _timer -= dt;
            _sinceConjure += dt;
            if (_timedSpell)
            {
                // Native live-Haste controls move the absolute phase boundaries,
                // even after release; a released impact is never repeated.
                float previousConjure = _conjureSeconds;
                _conjureSeconds = ConjureSeconds(world, owner, _info!.MetaMagic | AutoMeta(world, owner));
                _round = _conjureSeconds + _castSeconds + _recoverySeconds;
                _timer = (_phase == Phase.Conjure ? _conjureSeconds
                    : _phase == Phase.Cast ? _conjureSeconds + _castSeconds : _round) - _sinceConjure;
                // Keep the current preparation clip alive when Haste is removed.
                // Changing its deadline must not restart the authored animation or chant.
                if (_phase == Phase.Conjure && _timer > 0 && previousConjure != _conjureSeconds)
                    world.System<SpellSystem>().Notify("spell-conjure-timing", owner,
                        new { spell = Spell, presentation = _presentationId, remaining = _timer });
                // Native self-cast hands have an initial-duration cap, but track the
                // current total beneath it. A later flip can extend them again up to
                // that cap; this is deliberately not an earliest-ever deadline.
                if (_selfConjureLifetime && previousConjure != _conjureSeconds)
                    world.System<SpellSystem>().Notify("spell-conjure-lifetime", owner,
                        new
                        {
                            spell = Spell, presentation = _presentationId,
                            remaining = Math.Max(0, Math.Min(_initialConjureLifetime, _round) - _sinceConjure)
                        });
                // The measured self-cast body pose follows current recovery, independently
                // of the initial cap on hand models. Do not restart its release movement.
                if (_selfConjureLifetime && _phase is Phase.Cast or Phase.Recover && previousConjure != _conjureSeconds)
                    world.System<SpellSystem>().Notify("spell-cast-timing", owner,
                        new
                        {
                            spell = Spell, presentation = _presentationId,
                            remaining = Math.Max(0, _round - _sinceConjure)
                        });
            }
        }
        for (int guard = 0; guard < 8; guard++)
        {
            switch (_phase)
            {
                case Phase.Start:
                    if (!Begin(world, owner)) return End(world, owner, ActionStatus.Failed);
                    // Casting a spell ends a conversation the caster is part of (ConversationService.Fights; items not measured).
                    if (!IsItem && owner is Creature caster) world.System<Conversations.ConversationService>().Fights(caster);
                    _phase = Phase.Approach;
                    continue;
                case Phase.Approach:
                {
                    var s = Approach(world, owner, dt);
                    if (s == ActionStatus.Failed) return End(world, owner, ActionStatus.Failed);
                    if (s == ActionStatus.InProgress) return s;
                    if ((UsesCadence(owner) || _itemCadence && owner is Creature) && world.Time < world.System<Combat.CombatSystem>().NextCastTime((Creature)owner)
                        || !Instant && QuickMustWait(world, owner)
                        || _stalk && owner is Creature eyed && Rules.ForkBeholder.StalkRefusal(world, eyed, _slot!.SpellLevel, StalkAim(world, owner)) != null)
                    {
                        if (AtOnce)
                        {
                            Feedback(world, owner, _stalk ? Rules.ForkBeholder.StalkRefusal(world, (Creature)owner, _slot!.SpellLevel, StalkAim(world, owner)) ?? "You cannot cast that spell now."
                                : "You cannot cast that spell now.");
                            return End(world, owner, ActionStatus.Failed);
                        }
                        if (!_waitingReady)
                        {
                            _waitingReady = true;
                            world.System<SpellSystem>().Notify("spell-ready", owner, new { active = true });
                        }
                        return ActionStatus.InProgress;
                    }
                    if (!StartConjure(world, owner)) return End(world, owner, ActionStatus.Failed);
                    _phase = Phase.Conjure;
                    continue;
                }
                case Phase.Conjure:
                    if (!Concentrating(world, owner) && InterruptedEvent(world, owner)) return Interrupt(world, owner, LongLeft > 0 ? "long casting" : "concentration");
                    if (_timer > 0) return ActionStatus.InProgress;
                    if (LongCastWaits(world, owner, dt)) return ActionStatus.InProgress;
                    if (!StartCast(world, owner)) return End(world, owner, ActionStatus.Failed);
                    _phase = Phase.Cast;
                    continue;
                case Phase.Cast:
                    if (!Concentrating(world, owner) && InterruptedEvent(world, owner)) return Interrupt(world, owner, "concentration");
                    if (_timer > 0) return ActionStatus.InProgress;
                    Release(world, owner);
                    _phase = Phase.Recover;
                    _timer = _round - _sinceConjure;
                    continue;
                case Phase.Recover:
                    if (_timer > 0) return ActionStatus.InProgress;
                    RestartItemRound(world, owner);
                    return End(world, owner, ActionStatus.Done);
            }
        }
        return ActionStatus.InProgress;
    }

    // Native cast_clear: a committed cast retains release and recovery even when
    // ClearAllActions discards successors; newly queued commands wait behind it.
    public override bool RetainsAfterQueueClear(World world, GameObject owner) =>
        (_phase is Phase.Cast or Phase.Recover || _scroll && _phase == Phase.Conjure) && CanAct(world, owner);

    public override void Cancel(World world, GameObject owner)
    {
        _move?.Cancel(world, owner);
        if (_phase == Phase.Cast && !_released)
        {
            // A forced removal outside ordinary queue clearing still preserves the
            // committed release boundary. Normal ClearAllActions retains this action
            // through recovery. Death before release suppresses the spell.
            if (!_cancelledReleasePending)
            {
                _cancelledReleasePending = true;
                world.After(Math.Max(0, _timer), () =>
                {
                    if (_released || world.Get(owner.Id) != owner || !CanAct(world, owner)) return;
                    if (Concentrating(world, owner)) Release(world, owner);
                    else Lose(world, owner, "concentration");
                });
            }
        }
        else if (_phase == Phase.Conjure && !_released)
            world.System<SpellSystem>().Notify("spell-interrupted", owner, new { spell = Spell, reason = "cancelled" });
        if (_phase != Phase.Cast) FailedEvent(world, owner, 0);
        End(world, owner, ActionStatus.Failed);
    }

    /// <summary>
    /// An item use (not a potion) whose round has run out by its last update starts a fresh round there, held for the
    /// use's whole length, so the next queued use waits that long again (nwserver queue_cadence: scrolls with CastTime
    /// 4000, 5000 and 7000 are used 13, 15 and 19 s apart, a wand with CastTime 7000 every 15 s; spell casts don't do
    /// this).
    /// <para>
    /// Single or doubled: the round is still there, and the gap stays single, when the use's last
    /// update lands within its window: from D to D + L whole milliseconds, L being 1 ms when D is longer than the round
    /// by up to a second, else 0. The original's updates fall at arbitrary times, so the window is a 1-2 ms chance per
    /// use (nwserver queue_single: 1 and 13 single gaps in 144 in two runs for CastTime 3500-7000, none of them at 4000). OpenWinter's updates come every 33 ms
    /// aligned with the use's start, so how late the last one lands is drawn evenly within one update instead.
    /// </para>
    /// </summary>
    void RestartItemRound(World world, GameObject owner)
    {
        if (!_itemCadence || owner is not Creature user || user.IsDead) return;
        var combat = world.System<Combat.CombatSystem>();
        if (combat.TryState(user) is not { } state || state.SpellRoundEnd > world.Time) return;
        float round = Combat.CombatSystem.RoundSeconds, over = _round - round;
        if (over >= 0)
        {
            int leftoverMs = over > 0.0005f && over <= 1.0005f ? 1 : 0;
            int lateMs = (int)(UpdateLateness() * 1000f / GameServer.TickRate);
            if (lateMs <= leftoverMs) return;
        }
        combat.BeginSpellRound(user, Math.Max(round, _round));
    }

    /// <summary>Where within one server update an item use's last update lands, 0..1 (tests replace it).</summary>
    public static Func<float> UpdateLateness = () => Random.Shared.NextSingle();

    ActionStatus End(World world, GameObject owner, ActionStatus status)
    {
        if (_waitingReady)
        {
            _waitingReady = false;
            world.System<SpellSystem>().Notify("spell-ready", owner, new { active = false });
        }
        if (_potionReady)
        {
            _potionReady = false;
            world.System<SpellSystem>().Notify("potion-ready", owner, new { active = false });
        }
        owner.Locals.Objects.Remove(AttemptedTargetLocal);
        if (LongLeft > 0)
        {
            LongLeft = 0;
            Rules.ForkCastTimes.Note(owner, Spell, 0);
            if (status == ActionStatus.Failed && owner is Creature { IsPC: true } pc) world.Output?.SendMessage(pc, "Your long casting is broken off: the spell is lost.");
        }
        return status;
    }

    /// <summary>Local the combat package reads for GetAttemptedSpellTarget.</summary>
    public const string AttemptedTargetLocal = "__attempted_spell_target";

    // ------------------------------------------------------------------ phases

    bool Begin(World world, GameObject owner)
    {
        if (!SpellTable.Exists(world, Spell) || owner.Area == null) return false;
        if (owner is Creature { IsDead: true }) return false;
        // bCheat is ignored when a class is given; placeables and other non-creatures have no spellbook and always cheat.
        if (Class != -1) Cheat = false;
        if (owner is not Creature) Cheat = true;
        if (IsItem)
        {
            if (world.Get<Item>(ItemId) is not { } item || world.Inventory.Owner(item) != owner || ItemProperty is not { Useable: true }) return false;
            var style = ItemRules.SpellStyle(item.BaseItem);
            _potion = style == ItemRules.SpellItemStyle.Potion;
            _scroll = style == ItemRules.SpellItemStyle.Scroll;
            _itemCadence = !_potion;
            if (!world.Inventory.CanUseItemProperty(item, ItemProperty)) return Feedback(world, owner, "That item has no uses left.");
        }

        var target = world.Get(Target);
        if (Target != GameObject.InvalidId && target == null) return false;
        // A personal-range spell cast by a creature always lands on that creature, except at one of its own items: crafting
        // catches it there (Find Traps is personal with self and items as targets). A placeable (PRC's rod trick) keeps its target.
        if ((target == null && TargetLocation.Area == GameObject.InvalidId)
            || (owner is Creature && SpellTable.IsPersonal(world, Spell) && !(target is Item own && world.Inventory.Owner(own) == owner)))
        {
            target = owner;
            Target = owner.Id;
        }
        if (target != null)
        {
            var where = target is Item { Area: null } ti ? world.Inventory.Owner(ti) : target;
            if (where == null || where.Area != owner.Area) return false;
            // Like the original, a creature can only cast at another creature it sees (measured on NPCs;
            // players pick their targets from what they see).
            if (owner is Creature { HasPlayer: false } seer && target is Creature other && other != seer && !seer.Society.Seen.Contains(other.Id)) return false;
            if (owner is Creature mind && target is Creature erased && Rules.ForkUnaware.Of(mind, erased)) return false;   // 接口 287
            if (target != owner && !Rules.ForkPlaneLayer.SpellReaches(world, owner, where, Spell)) return false;   // 接口 330: another layer of the plane
        }
        else if (TargetLocation.Area != owner.Area.Id) return false;

        if (owner is Creature under && Rules.CreatureRules.IsBurrowing(under)) return Feedback(world, owner, "You can't do that while burrowing.");
        if (target is Creature below && below != owner && Rules.CreatureRules.IsBurrowing(below)) return Feedback(world, owner, "You can't reach it under the ground.");

        if (Rules.ForkTimeStop.HeldFrom(target is Item { Area: null } carried ? world.Inventory.Owner(carried) : target, owner)) return Feedback(world, owner, Rules.ForkTimeStop.Refusal);
        if (Combat.ForkCannotTarget.Barred(target, owner)) return Feedback(world, owner, Combat.ForkCannotTarget.Refusal);   // request 721

        if (FormAbility && (owner is not Creature formed || !Rules.EffectSystem.FormAbilities(world, formed).Contains(Spell))) return false;
        if (FormAbility && !Rules.ForkFormAbility.Allow(world, (Creature)owner, Spell)) return Feedback(world, owner, "You can't use that ability now.");
        if (!Fake && !Cheat && FeatId < 0 && !IsItem && !FormAbility)
        {
            if (owner is not Creature c) return false;
            if (c.Locals.Ints.GetValueOrDefault(Rules.ForkRebirth.ProtoLocal) > 0) return Feedback(world, owner, "You can't cast spells in this body yet.");   // request 731 (3)
            // A polymorphed player casts nothing from its spellbook, silently (visual scene polymorphpc: assigned
            // casts of a spell she has and of the form's Dispel Magic, and a greyed quickbar spell).
            if (c.IsPC && c.PolymorphForm != null && !Rules.ForkPolyKeep.Keeps(c) && !Rules.ForkForms.Switches(world, Spell)) return false;   // request 742
            _slot = SpellSlots.Find(world, c, Spell, MetaMagic, Class, DomainLevel, Spontaneous, anyMetaInClass: FromPlayer);
            if (_slot == null) return Feedback(world, owner, "You cannot cast that spell now.");
            if (!Rules.ForkSchools.MayCast(world, c, _slot.Class, Spell)) return Feedback(world, owner, "That school of magic is prohibited to you.");
            // G10: what the spell's components lack is said before it starts, not after the casting is over.
            if (_slot.Kind is not (SlotKind.Ability or SlotKind.Power) && Rules.ForkPreCast.Missing(world, c, Spell, _slot.Class, Target, MetaMagic) is { Count: > 0 } lacking)
            {
                foreach (var line in lacking) Feedback(world, owner, line);
                Rules.ForkFocusShop.Offer(world, c, Spell, _slot.Class);
                Rules.ForkMaterialShop.Offer(world, c, Spell, _slot.Class);
                return false;
            }
            _stalk = _slot.Kind is not (SlotKind.Ability or SlotKind.Power) && Rules.ForkBeholder.StalkClass(world, _slot.Class);
            if (_stalk && Rules.ForkBeholder.StalksOwed(world, c) > 0) return Feedback(world, owner, "You must choose which eyestalk to give up first.");
        }
        if (!Fake && owner is Creature cc && UsesSlot)
        {
            var k = EffectConstants.Of(world);
            if (!IsPower && SpellTable.Verbal(world, Spell) && !Has(world, owner, NwRules.MetaSilent) && EffectQueries.Has(cc, k["EFFECT_TYPE_SILENCE"]))
                return Feedback(world, owner, "You cannot cast spells while silenced.");
            if (!IsPower && !IsItem && Rules.NullField.Magic(world, cc)) return Feedback(world, owner, "Magic does not work here.");
            // A polymorphed NPC still casts the spells it has, and doesn't use them up (parity suite
            // fx_poly_abilities: bear102); a player was refused above.
            if (EffectQueries.Has(cc, k["EFFECT_TYPE_POLYMORPH"]) && !Rules.ForkPolyKeep.Keeps(cc))
            {
                if (cc.IsPC) return false;
                _polymorphFree = true;
            }
        }
        // 接口 156: a calmed creature casts no hostile spell.
        if (Spell >= 0 && Rules.ForkConditions.Pacified(owner) && SpellTable.Hostile(world, Spell))
            return Feedback(world, owner, "你心神安定，不能施放敌对法术。");
        if (!Fake && owner is Creature shut && Combat.ForkEncase.Encased(shut)
            && !Combat.ForkEncase.MayCast(IsPower, IsItem, FeatId >= 0,
                SpellTable.Verbal(world, Spell) && !Has(world, owner, NwRules.MetaSilent), SpellTable.Somatic(world, Spell) && !Has(world, owner, NwRules.MetaStill)))
            return Feedback(world, owner, "You cannot do that inside the cocoon.");
        // Request 578 item 6 (Apopsi): a power wiped from the mind, whether it was learned or came with a class.
        if (!Fake && IsPower && owner.Locals.Ints.GetValueOrDefault(PowerLostLocal + Spell) == 1)
            return Feedback(world, owner, "这项异能已从你心中抹去。");
        if (!Fake && owner is Creature held && GrappleBars(world, held) is { } why)
            return Feedback(world, owner, why);
        if (!Fake && owner is Creature formless && Rules.NullField.Barred(world, formless, Spell))
            return Feedback(world, owner, "你现在用不了超自然能力。");
        // Request 597 item 8: a creature forbidden spell-likes, psi-likes, activated items or metamagic.
        if (!Fake && owner is Creature barred && Rules.ForkForbid.Refuses(barred, IsItem, _potion, IsPower,
                _slot is { Kind: SlotKind.Ability } || _slot == null && FeatId >= 0, _slot?.Meta ?? 0))
            return Feedback(world, owner, Rules.ForkForbid.Refusal);
        // Pacified (request 221): nothing hostile.
        if (!Fake && owner is Creature calm && Combat.ForkPacified.Is(calm) && SpellTable.Hostile(world, Spell))
            return Feedback(world, owner, "You cannot do that while pacified.");
        // An immediate action isn't the time to walk up to the target.
        if (Immediate && Target != owner.Id && Vector3.Distance(owner.Position, AimPoint(world)) > SpellTable.Range(world, Spell) * (Has(world, owner, Rules.ForkMetaMagic.Enlarge) ? 2f : 1f) + 1.5f)
            return Feedback(world, owner, "That is too far away.");
        if (!CanAct(world, owner)) return false;
        owner.Locals.Objects[AttemptedTargetLocal] = Target;
        return true;
    }

    /// <summary>
    /// Request 575 (PHB p.156), under the tabletop grapple: in a grapple a spell with a somatic component can't be cast, and nothing that takes
    /// more than a standard action to cast can be begun. Why not, or null. A scroll is cast like the spell; other items and the abilities of feats have no components of their own.
    /// </summary>
    public string? GrappleBars(World world, Creature c)
    {
        var combat = world.System<Combat.CombatSystem>();
        bool scroll = IsItem && world.Get(ItemId) is Item { BaseItem: BaseScroll or BaseSpellScroll };
        if (Spell < 0 || IsItem && !scroll || !combat.GrappleReplaced || !combat.InGrapple(c)) return null;
        if (!IsPower && FeatId < 0 && SpellTable.Somatic(world, Spell) && !Has(world, c, NwRules.MetaStill))
            return "擒抱中不能施放需要姿势的法术。";
        return Rules.ForkCastTimes.Of(world, Spell, FeatId, c).Seconds > 6f ? "擒抱中不能施放施法时间超过一个标准动作的法术。" : null;
    }

    GameObject? TargetObject(World world) => world.Get(Target);

    const int BaseScroll = 54, BaseSpellScroll = 75;

    /// <summary>Creature local int, followed by the power's spells.2da row: 1 and the power can't be manifested.</summary>
    public const string PowerLostLocal = "OW_POWER_LOST_";

    /// <summary>Where the spell is aimed (the holder of a targeted item in an inventory).</summary>
    Vector3 AimPoint(World world)
    {
        var t = TargetObject(world);
        if (t is Item { Area: null } item && world.Inventory.Owner(item) is { } holder) return holder.Position;
        return t?.Position ?? TargetLocation.Position;
    }

    /// <summary>Where a stalk bears: the caster's own place for a spell on itself (no quarter is used).</summary>
    Vector3 StalkAim(World world, GameObject owner) => Target == owner.Id ? owner.Position : AimPoint(world);

    /// <summary>Whether this cast would go through a spell stalk (Rules.ForkBeholder): a free action.</summary>
    public bool WouldUseStalk(World w, Creature c)
    {
        if (Fake || Cheat || FeatId >= 0 || IsItem) return false;
        var slot = SpellSlots.Find(w, c, Spell, MetaMagic, Class, DomainLevel, Spontaneous, anyMetaInClass: FromPlayer);
        return slot != null && slot.Kind is not (SlotKind.Ability or SlotKind.Power) && Rules.ForkBeholder.StalkClass(w, slot.Class);
    }

    /// <summary>Steps an <see cref="AtOnce"/> cast outside the action queue until it ends.</summary>
    public static void RunAtOnce(World w, Creature c, CastSpellAction action, int tries = 0)
    {
        action.AtOnce = true;
        for (int i = 0; i < 6; i++)
        {
            ActionStatus s;
            using (w.Acting(c)) s = action.Step(w, c, 0f);
            if (s != ActionStatus.InProgress) return;
        }
        if (tries >= 20 || c.IsDestroyed) { action.Cancel(w, c); return; }
        w.After(0.1, () => RunAtOnce(w, c, action, tries + 1), persist: false);
    }

    /// <summary>An Enlarge Spell waiting on the item about to be used: a wand's or staff's trigger, or a hellfire infusion.</summary>
    bool ItemEnlarged(World world, GameObject owner)
    {
        if (!IsItem || owner is not Creature c || world.Get<Item>(ItemId) is not { } item || ItemRules.SpellStyle(item.BaseItem) != ItemRules.SpellItemStyle.Ordinary) return false;
        int trigger = ItemProperty is { } p && Inventory.InventorySystem.ChargesPerUse(p) is > 0 and var charges ? Rules.ForkIncantatrix.PendingTrigger(world, c, item, Spell, charges).Meta : 0;
        return ((trigger | Rules.ForkHellfire.PendingInfusion(c)) & Rules.ForkMetaMagic.Enlarge) != 0;
    }

    ActionStatus Approach(World world, GameObject owner, float dt)
    {
        if (owner is not Creature) return ActionStatus.Done;
        if (Target == owner.Id)
        {
            if (!_emitterAsked && !Fake && !IsItem)
            {
                _emitterAsked = true;
                Combat.ForkStack.BeforeCast(world, owner, Spell, owner);                                      // a held charge is lost
                if (IsPower) Rules.ForkPsicrystal.BeforeCast(world, owner, Spell, owner);
            }
            return ActionStatus.Done;
        }
        var point = AimPoint(world);
        float range = SpellTable.Range(world, Spell, owner, CasterLevel >= 0 ? CasterLevel : (_slot?.CasterLevel ?? 0) + (_slot != null && !IsPower && !IsItem && FeatId < 0 && owner is Creature rc ? Rules.ForkSpellCl.Amount(world, rc, Spell) : 0)) * (IsPower && _slot != null ? Rules.ForkPsionics.RangeFactor(_slot.Options) : Has(world, owner, Rules.ForkMetaMagic.Enlarge) || ItemEnlarged(world, owner) ? 2f : 1f);   // Enlarge Spell, Enlarge Power
        // The spell comes out of another creature or object (Rules.ForkSpellEmitter): range is the emitter's to keep.
        if (!_emitterAsked && !Fake && !IsItem)
        {
            _emitterAsked = true;
            Combat.ForkStack.BeforeCast(world, owner, Spell, TargetObject(world));   // companion familiar delivers touch spells
            if (IsPower) Rules.ForkPsicrystal.BeforeCast(world, owner, Spell, TargetObject(world));   // psicrystal, touch powers
            var (emitter, refusal) = Rules.ForkSpellEmitter.Begin(world, owner, Spell, TargetObject(world), point, range);
            if (refusal != null) { Feedback(world, owner, refusal); return ActionStatus.Failed; }
            _emitter = emitter?.Id ?? GameObject.InvalidId;
        }
        if (Instant || _emitter != GameObject.InvalidId) return ActionStatus.Done;
        float dist = Vector2.Distance(new(owner.Position.X, owner.Position.Y), new(point.X, point.Y));
        var t = TargetObject(world);
        // A creature is cast at from the spell's range plus both creatures' CREPERSPACE, less 0.2 m (parity suite
        // cast_reach: Light, touch 2.25 m, bandit at bandit 3.05 m, ogre at fire giant 4.65 m; Haste 8.8 m).
        float margin = t == null ? 0.3f
            : t is Creature tc ? MoveAction.PersonalSpace(world, (Creature)owner) + MoveAction.PersonalSpace(world, tc) - 0.2f
            : 0.25f;
        if (dist <= range + margin + 0.001f)
        {
            Movement.Stop((Creature)owner);
            _move = null;
            return ActionStatus.Done;
        }
        if (AtOnce) { Feedback(world, owner, "The target is out of range."); return ActionStatus.Failed; }
        // A location move ignores MoveAction.Range, so it walks (and paths) toward the spell's
        // centre; the range check above stops it at the measured range + margin each tick.
        // Aiming at a computed stopping point instead could leave it on unwalkable ground.
        _move ??= new MoveAction
        {
            TargetObject = t is Item { Area: null } ? world.Inventory.Owner((Item)t)?.Id ?? GameObject.InvalidId : t?.Id ?? GameObject.InvalidId,
            // A creature is walked up to exactly the casting distance, so the caster brakes to a stop there as from
            // any move: on nwserver the cast after a walk starts as late as an ActionMoveToObject to that distance
            // would end (breath_timing: a red dragon 12 m out walks 7.55 m in 2.1 s, then breathes 2.5 s later).
            Target = point, Range = t is Creature ? range + margin : Math.Max(0.5f, range * 0.9f), Timeout = 30f,
            // Casters run into range (cast_crowd: about 4 m/s from 8 m out, the Light landing 1.8 s after arrival).
            Run = true, RetryWait = false,
        };
        var s = _move.Step(world, owner, dt);
        if (s != ActionStatus.InProgress) _move = null;
        // Blocked by another creature on the way (casters crowding one target): wait a moment and go round, as the
        // original's casters do (cast_crowd: six casters abreast all reach a touch target), rather than give up.
        if (s == ActionStatus.Failed && owner is Creature { } blocked && blocked.LastBlockedAt == world.ActionGameTime && t != null && !t.IsDestroyed
            && (_blockedSince ??= world.Time) > world.Time - 30)
            return ActionStatus.InProgress;
        return s;
    }

    double? _blockedSince;
    bool _emitterAsked;

    /// <summary>Seconds of a long casting (Rules.ForkCastTimes) still to go; 0 outside one.</summary>
    public float LongLeft;
    bool _longAsked;

    /// <summary>The conjuring is over: a spell with a long casting time keeps its caster at it. True while it lasts.</summary>
    bool LongCastWaits(World world, GameObject owner, float dt)
    {
        if (!_longAsked)
        {
            _longAsked = true;
            if (Fake || Instant || IsItem || owner is not Creature) return false;
            LongLeft = Rules.ForkCastTimes.Begin(world, owner, Spell, FeatId, _conjureSeconds + _castSeconds);
            if (LongLeft <= 0) return false;
            // A grappled caster can't begin it at all (request 144): StartCast refuses it, unspent.
            if (!Free && owner is Creature grappled && Rules.ForkPreCast.TooSlowToBegin(world, grappled, Spell, SpellLikeAbility || _slot?.Kind is SlotKind.Ability or SlotKind.Power)) { LongLeft = 0; return false; }
            // The spell is committed from here: breaking off loses it.
            if (StaticRefuses(world, owner)) { LongLeft = 0; return false; }   // StartCast loses it, unspent
            Spend(world, owner);
            if (Rules.ForkCastTimes.Auto(world, owner)) Rules.ForkCastTimes.Skip(world, owner);
            return true;
        }
        if (LongLeft <= 0) return false;
        LongLeft -= dt;
        if (LongLeft > 0)
        {
            Rules.ForkCastTimes.Note(owner, Spell, LongLeft);
            return true;
        }
        LongLeft = 0;
        Rules.ForkCastTimes.Note(owner, Spell, 0);
        return false;
    }
    /// <summary>The creature or object this cast comes out of instead of its caster (Rules.ForkSpellEmitter).</summary>
    uint _emitter = GameObject.InvalidId;

    // Native turn_queue measures Turn Undead alongside ordinary spell cadence.
    // Do not infer timing for every spell-like feat from this one control.
    bool UsesCadence(GameObject owner) => owner is Creature && !Instant && !_stalk && !Fake && !IsItem
        && (FeatId < 0 || FeatId == NwRules.FeatTurnUndead);

    int _autoMeta = -1;

    /// <summary>The metamagic this cast gets for free from the caster's Automatic Quicken/Silent/Still Spell feats (a slot-cast spell of a low enough level).</summary>
    int AutoMeta(World world, GameObject owner)
    {
        if (_autoMeta >= 0) return Allowed(world, _autoMeta);
        _autoMeta = _slot is { Kind: not SlotKind.Ability } s && owner is Creature c && FeatId < 0 && !IsItem && s.SpellLevel >= 0
            ? Rules.ForkMetaMagic.AutoMeta(world, c, s.SpellLevel) | Rules.ForkRaceWords.FreeStill(world, c, s)
                | (s.Kind == SlotKind.Power ? 0 : Rules.ForkRuneCircleCasting.Quicken(world, c)) : 0;
        return Allowed(world, _autoMeta);
    }

    /// <summary>The Sudden metamagic waiting for this cast (not used up until it conjures): it already counts for reach and silence.</summary>
    int Sudden(World world, GameObject owner) =>
        _slot != null && FeatId < 0 && !IsItem && owner is Creature c
            ? Allowed(world, Rules.ForkMetaMagic.PendingSudden(world, c, Spell, _slot.Meta, SlotLevel(world, c)) | Rules.ForkIncantatrix.PendingInstant(world, c, Spell, _slot.Class, OwnLevel(world, c), _slot.Meta))
            : 0;

    /// <summary>The level of the slot the spell is cast from (a metamagic rod goes by it), else the spell's own level.</summary>
    int SlotLevel(World world, Creature who) => _slot is { SpellLevel: >= 0 } s ? s.SpellLevel : OwnLevel(world, who);

    /// <summary>The spell's own level for the class whose slot casts it.</summary>
    int OwnLevel(World world, Creature who)
    {
        int level = _slot != null && _slot.Class != NwRules.ClassInvalid ? CreatureRules.SpellLevelFor(world, who, _slot.Class, Spell) : -1;
        return level >= 0 ? level : SpellTable.Innate(world, Spell);
    }

    /// <summary>Whether the cast has this metamagic, from its slot or for free.</summary>
    bool Has(World world, GameObject owner, int meta) =>
        (((_slot?.Meta ?? (StolenId > 0 || SpellLikeAbility ? SlotlessMeta : NwRules.MetaNone)) | Sudden(world, owner)) & meta) == meta || (AutoMeta(world, owner) & meta) != 0;

    float ConjureSeconds(World world, GameObject owner, int meta)
    {
        float authored = SpellTable.ConjureSeconds(world, Spell);
        // Tabletop rules: the spell goes off at the end of the round (half a second of release follows the conjuring).
        if (FullRoundSpontaneous(world, owner)) return Math.Max(authored, Combat.CombatSystem.RoundSeconds - 0.5f);
        // The stock rule's "minimum" name is misleading: measured 0/200/1500/4000ms
        // controls cap Quicken at 500ms and preserve authored times below the cap.
        if ((meta & NwRules.MetaQuicken) != 0)
            return Math.Min(authored, Ruleset.Float(world, "QUICKENED_SPELL_MINIMUM_CONJURE_TIME", 500) / 1000f);
        return Rushed(world, owner)
            ? authored * Ruleset.Float(world, "HASTED_SPELL_CONJURE_TIME_MODIFIER", 0.5f) : authored;
    }

    bool StartConjure(World world, GameObject owner)
    {
        if (!CanAct(world, owner)) return false;
        if (FeatId == NwRules.FeatTurnUndead && owner is Creature featUser
            && !CreatureRules.HasFeat(world, featUser, FeatId)) return false;
        if (FeatId >= 0 && !IsItem && owner is Creature singer && !Rules.ForkSongs.Performs(world, singer, Spell)) return false;   // request 456 item 26
        BroadcastEvent(world, owner);
        // Casting a spell ends stealth as the casting starts, and GetDetectMode reads 2 from then on
        // (nwserver, stealth_modes; an item's spell ends it when used, in StartCast).
        if (!IsItem && owner is Creature stealthy)
        {
            stealthy.DetectAlert = true;
            world.System<Skills.SkillSystem>().BreakStealth(stealthy);
            // A singer can't cast a spell and keep singing (PHB p.29).
            if (_slot is { Kind: not SlotKind.Ability } && FeatId < 0) Rules.ForkSongs.Casting(world, stealthy);
        }
        var target = TargetObject(world);
        if (_stalk && owner is Creature eyed)   // a stalk turns to its mark; the creature doesn't
            Rules.ForkBeholder.NoteStalkCast(world, eyed, _slot!.SpellLevel, StalkAim(world, owner),
                sung: SpellTable.Verbal(world, Spell) && !Has(world, owner, NwRules.MetaSilent));
        else Face(world, owner, AimPoint(world));
        var spells = world.Resources;
        // A cast without a slot (bCheat, feats, items) has no metamagic, whatever the script asked for.
        int meta = _slot?.Meta ?? (StolenId > 0 || SpellLikeAbility ? SlotlessMeta : NwRules.MetaNone);   // a stolen spell keeps the metamagic it was prepared with
        _noQuicken = QuickSpent(world, owner);
        // what this cast mustn't take counts as already there, so a Sudden ability isn't used up on it
        int held = Held(world);
        int sudden = _slot != null && FeatId < 0 && !IsItem && owner is Creature sc ? Rules.ForkMetaMagic.TakeSudden(world, sc, Spell, meta | held, SlotLevel(world, sc)) : 0;   // the Sudden ... feats
        meta |= sudden;
        if (_slot != null && FeatId < 0 && !IsItem && owner is Creature incant)
        {
            int own = OwnLevel(world, incant);
            meta |= Rules.ForkIncantatrix.TakeInstant(world, incant, Spell, _slot.Class, own, meta | held) & ~held;
            meta |= Rules.ForkIncantatrix.TakeCooperative(world, incant, Spell, own, meta);
        }
        int word = _slot is { Kind: not SlotKind.Ability } && FeatId < 0 && !IsItem && owner is Creature wc ? Rules.ForkRaceWords.TakeMeta(world, wc, Spell, meta | held) : 0;   // Naenhoon
        meta |= word;
        // An enhanced plane's free metamagic (G8 planes): scripts see it, as a slot's own; quicken still once a round.
        if (_slot != null && FeatId < 0 && !IsItem && owner is Creature planar)
            meta |= world.System<Rules.ForkPlaneSystem>().Magic.Enhancement(planar, Spell, _slot.SpellLevel) & (_noQuicken ? ~NwRules.MetaQuicken : ~0);
        // Request 534: a healing circle maximizes healing spells; scripts see it, like a slot's own.
        if (_slot != null && FeatId < 0 && !IsItem && !IsPower && owner is Creature circled)
            meta |= Rules.ForkRuneCircleCasting.Maximize(world, circled, Spell);
        int slotMeta = meta;
        _fastMeta = false;
        if (!Fake && !IsPower && _slot is { Song: false } && owner is Creature specialist && FullRoundSpontaneous(world, owner))
            _fastMeta = Rules.ForkMetaMagic.TakeFast(world, specialist);   // request 733
        if (!Fake && _slot != null && FeatId < 0 && !IsItem && !IsPower && owner is Creature quickMeta && world.Pnp(PnpRule.Metamagic)
            && (_slot.Kind == SlotKind.Known || _slot.Spontaneous) && _slot.Meta != NwRules.MetaNone)
            Rules.ForkMetaMagic.SpendQuick(world, quickMeta, _slot.Meta);   // request 456, 8
        meta |= AutoMeta(world, owner);   // free metamagic from the Automatic ... Spell feats; scripts still see the slot's own
        if (!Fake && !IsItem && (_slot != null || StolenId > 0) && FeatId < 0 && (meta & NwRules.MetaQuicken) != 0 && owner is Creature quickener)
            quickener.LastQuickCastAt = world.Time;
        if (_slot is { Kind: SlotKind.Ability, Ability.Swift: true }) meta |= NwRules.MetaQuicken;   // 接口 242: no casting time
        if (!IsItem && owner is Creature breather && Rules.ForkQuickBreath.Applies(world, breather, Spell)) meta |= NwRules.MetaQuicken;   // request 643
        if (IsPower && (_slot!.Options & (int)Rules.ForkPsionics.Option.Quicken) != 0)            // Quicken Power: no casting time, once a round
        {
            meta |= NwRules.MetaQuicken;
            if (!Fake && owner is Creature mind) mind.LastQuickCastAt = world.Time;
        }
        int cls = _slot?.Class ?? (Copy ? CopyClass : Class >= 0 && !Cheat ? Class : NwRules.ClassInvalid);
        int level = _slot?.SpellLevel ?? (Copy ? CopyLevel : StolenId > 0 ? StolenLevel : -1);
        if (level >= 0) level = Math.Min(9, level + Rules.ForkMetaMagic.HeightenBy(word));
        if (level < 0 && DomainLevel > 0 && FeatId < 0 && !IsItem) level = DomainLevel;
        if (level < 0 && cls != NwRules.ClassInvalid) level = CreatureRules.SpellLevelForClass(world, cls, Spell);
        if (level < 0) level = SpellTable.Innate(world, Spell);
        // A cheat cast is at caster level 10 with a save DC of 13 + the innate level, whoever casts it.
        bool cheat = _slot == null && Cheat && !Copy && FeatId < 0 && !IsItem && owner is Creature;
        int casterLevel = CasterLevel >= 0 ? CasterLevel : _slot?.CasterLevel
            ?? (cheat ? CheatCasterLevel : SpellSlots.CheatCasterLevel(world, owner, Spell));
        int thematic = 0;
        if (CasterLevel < 0 && _slot != null && !IsPower && !IsItem && FeatId < 0 && owner is Creature clCaster)
        {
            if (_slot.Kind != SlotKind.Ability) thematic = Rules.ForkSpellThematics.Bonus(world, clCaster, Spell);   // request 686
            casterLevel = Math.Max(1, casterLevel + Rules.ForkSpellCl.Amount(world, clCaster, Spell) + thematic);   // request 402: fork_spellcl
        }
        // request 408: a spell-like ability (an ability entry, or a feat's innate cast no class slot pays for) at its own caster level
        bool spellLike = owner is Creature && !IsItem && !IsPower && !Copy && (SpellLikeAbility || _slot is { Kind: SlotKind.Ability } || _slot == null && FeatId >= 0 && cls == NwRules.ClassInvalid);
        if (spellLike && CasterLevel < 0 && Rules.ForkSpellLikeAbility.CasterLevel(world, (Creature)owner) is >= 0 and var slaLevel) casterLevel = slaLevel;
        _info = new SpellCastInfo
        {
            SpellLike = spellLike,
            SlaDcAbility = _slot is { Kind: SlotKind.Ability, Ability: { } sla } ? sla.DcAbility : -1,
            SpellId = Spell,
            CasterLevel = Math.Max(1, casterLevel),
            ThematicAdded = thematic != 0,
            MetaMagic = slotMeta,
            SaveDC = SaveDc > 0 ? SaveDc : FormAbility && owner is Creature fc && Rules.ForkFormAbility.Dc(world, fc) is > 0 and var formDc ? formDc : cheat ? 13 + SpellTable.Innate(world, Spell) : -1,
            FeatId = FeatId,
            ClassType = cls,
            SpellLevel = level,
            SlotLevel = _slot is { Kind: not SlotKind.Ability } used ? used.SlotLevel : StolenId > 0 && !StolenAbility ? StolenSlotLevel : -1,
            StolenClass = StolenId > 0 && !StolenAbility ? StolenClass : -1,
            Spontaneous = _slot?.Spontaneous ?? false,
            DomainLevel = _slot is { Domain: true } ? _slot.SpellLevel - Rules.ForkMetaMagic.HeightenBy(_slot.Meta) : 0,   // the domain's own level; SpellSaveDC adds Heighten's
            Instant = Instant,
            Copied = Copy,
            CastItem = IsItem ? ItemId : GameObject.InvalidId,
            Target = target?.Id ?? GameObject.InvalidId,
            TargetLocation = target != null ? world.System<SpellSystem>().TargetLocationOf(target) : TargetLocation,
            ExtraTargets = Rules.ForkCastTargets.Check(world, owner, Rules.ForkCastTargets.TakeQueued(owner) ?? ExtraTargets),
        };
        if (!Fake && !IsItem && !IsPower && _slot != null && FeatId < 0 && owner is Creature overcomer)
            _info.IgnoreResist = Rules.ForkMetaMagic.TakeIgnoreResist(world, overcomer);   // request 768 (1)

        // Item creation that can't be made: told before anything is spent (the slot stays)
        if (!Fake && !IsItem && !IsPower && owner is Creature previewer && previewer.IsPC && target is Item blankTarget && Rules.ItemCreation.Preview(world, previewer, _info, blankTarget)) return false;
        if (!Fake && !IsItem && !IsPower && owner is Creature filler && target is Item vessel && Rules.ForkSpellVessel.Preview(world, filler, _info, vessel)) return false;   // request 720
        _timedSpell = UsesCadence(owner);
        // Correlate release with its preparation even if a later action starts first.
        if (_timedSpell) _presentationId = world.NextEventSequence(0);
        bool quick = Instant || _stalk || (!_timedSpell && ((meta & NwRules.MetaQuicken) != 0 || _bonus));
        // Native potion_times/potionpc: drinking ignores spell-table times. The first
        // second is cancellable; release is at 1.75s and the action ends at 2.5s, even in combat.
        float conjure = _timedSpell ? ConjureSeconds(world, owner, meta) : _potion ? 1f : _scroll ? 2f : quick || IsItem ? 0f : SpellTable.ConjureSeconds(world, Spell);
        _conjureSeconds = conjure;
        float cast = _potion ? 0.75f : quick ? 0f : SpellTable.CastSeconds(world, Spell);
        bool inCombat = owner is Creature cr && world.System<Combat.CombatSystem>().IsInCombat(cr);
        // Native cast_clock varies authored ConjTime/CastTime independently: impact is always
        // ConjTime + 0.5s, then CastTime is spent recovering. Blank times are zero, not defaults.
        float release = _potion ? 0.75f : quick ? 0 : 0.5f;
        _round = quick ? 0 : conjure + release + cast;
        if (inCombat && !_timedSpell && !quick && !Fake && !_potion) _round = Math.Max(_round, Combat.CombatSystem.RoundSeconds);
        if (_timedSpell)
        {
            var c = (Creature)owner;
            bool fast = !FullRoundSpontaneous(world, owner) && ((meta & NwRules.MetaQuicken) != 0 || _bonus || Rushed(world, c));
            float length = fast ? Ruleset.Float(world, "FAST_SPELLCAST_ROUND", 3000) / 1000f : Combat.CombatSystem.RoundSeconds;
            // A cast longer than its round stretches the round to its end (nwserver queue_cadence: ConjTime 1500 +
            // CastTime 5000 ends its rounds 7 s apart, and the next cast starts then).
            world.System<Combat.CombatSystem>().BeginSpellRound(c, Math.Max(length, _round));
        }
        else if (_itemCadence && owner is Creature itemUser)
        {
            // Native item_use_clock/more: scrolls, wands, equipped staves and rods
            // reserve the ordinary six-second round even when Haste is present, stretched to the use's end when the
            // use is longer, and it ends with OnEndCombatRound (queue_cadence).
            world.System<Combat.CombatSystem>().BeginSpellRound(itemUser, Math.Max(Combat.CombatSystem.RoundSeconds, _round));
        }
        _sinceConjure = 0;
        _hits = null;
        if (owner is Creature runner && !IsItem) ForkRun.Stop(world, runner);          // a run ends with a cast

        if (!Fake && !IsItem)
        {
            var counter = IsPower ? null : world.System<SpellSystem>().TryCounter(owner, _info);
            if (counter != null) return Lose(world, owner, "countered");
            // An Occult Slayer's readied strike at whoever casts here, a spell or a spell-like ability, on the defensive or not.
            if (owner is Creature watched && (IsPower || Combat.OccultSlayerRules.IsMagic(world, Spell)))
            {
                _startingConjure = true;
                try { world.System<Combat.CombatSystem>().StrikeCaster(watched); }
                finally { _startingConjure = false; }
            }
            // Casting a spell provokes attacks of opportunity, for players and NPCs alike, from a class slot or as a
            // cheat cast (nwserver strike_back: an NPC wizard's second Magic Missile next to a creature its first had
            // hurt drew its attack, cheat cast or not), but not in Defensive Casting mode (strike_back adj.def), nor a
            // spell-like ability, a feat, an item or anything that isn't a real spell (spells.2da UserType 1), nor with
            // Epic Improved Combat Casting, nor quickened unless the caster is hasted.
            // Request 620, tabletop rules: a spell-like ability and the manifesting of a power provoke too (SRD, "Spell-Like Abilities"; XPH
            // "Manifesting a Power"); a supernatural ability does not.
            if (owner is Creature caster && !Immediate && !FormAbility
                && ((UsesSlot || _slot == null && Cheat && (!StolenAbility || Combat.ForkClassRules.Pnp(world))) && FeatId < 0 && SpellTable.Table(world).GetInt(Spell, "UserType", 1) == 1
                    || Combat.ForkClassRules.Pnp(world) && (IsPower || FeatId < 0 && _slot?.Kind == SlotKind.Ability && SpellTable.Table(world).GetInt(Spell, "UserType", 1) == 1
                        && !Rules.NullField.IsSupernatural(world, Spell)))
                && !(_slot is { Kind: SlotKind.Ability } && Combat.ForkClassRules.Pnp(world) && caster.SpellAbilities.Any(a => a.Spell == Spell && a.Supernatural))   // request 731
                && !caster.ActionModes.Contains(ActionModeDefensiveCast)
                && !CreatureRules.HasFeat(world, caster, FeatEpicImprovedCombatCasting, ignoreUses: true)
                && ((meta & NwRules.MetaQuicken) == 0 || QuickenedProvokes(world, CreatureRules.IsHasted(caster))))
            {
                _startingConjure = true;
                try { world.System<Combat.CombatSystem>().ProvokeAttacksOfOpportunity(caster, "spell"); }
                finally { _startingConjure = false; }
            }
        }

        var row = SpellTable.Table(world);
        _selfConjureLifetime = _timedSpell && Target == owner.Id && conjure > 0 && row.Get(Spell, "CastAnim").Equals("self", StringComparison.OrdinalIgnoreCase);
        _initialConjureLifetime = _round;
        bool silent = (meta & NwRules.MetaSilent) != 0;
        string voice = silent ? "" : row.Get(Spell, owner is Creature { Gender: 1 } ? "ConjSoundFemale" : "ConjSoundMale");
        int anim = SpellTable.ConjureAnimation(row.Get(Spell, "ConjAnim"));
        // Native scrollphase: the two-second read clip is preparation, followed
        // by castout even for a self-targeted Mage Armor scroll.
        if (_scroll) world.Output?.PlayAnimation(owner, 112, 1, conjure);
        if (conjure > 0 && !IsItem)
        {
            if (anim >= 0) world.Output?.PlayAnimation(owner, anim, 1, conjure);
            var themed = Themed(owner);   // request 688
            world.System<SpellSystem>().Notify("spell-conjure", owner, new
            {
                spell = Spell, presentation = _presentationId, target = Target, pos = SpellSystem.Vec(AimPoint(world)), duration = conjure,
                conjureLifetime = _selfConjureLifetime ? (float?)_initialConjureLifetime : null,
                animation = row.Get(Spell, "ConjAnim"), headVfx = Look(world, themed, "Head", row.Get(Spell, "ConjHeadVisual")),
                handVfx = Look(world, themed, "Hand", row.Get(Spell, "ConjHandVisual")),
                groundVfx = Look(world, themed, "Ground", row.Get(Spell, "ConjGrndVisual")), sound = row.Get(Spell, "ConjSoundVFX"), voice, metaMagic = meta, fake = Fake,
            });
        }
        if (_potion)
        {
            // Native potionstance: weapon-ready pose during preparation/drinking, while
            // GetIsInCombat remains false. This is presentation, not combat state.
            _potionReady = true;
            world.System<SpellSystem>().Notify("potion-ready", owner, new { active = true });
        }
        _timer = conjure;
        _castSeconds = release;
        _recoverySeconds = cast;
        // "X casting <spell>" to the players near, each by her Spellcraft (castlines); instant casts, items, creature
        // abilities and feats (spells.2da UserType 2 and 3) print none (castlines3).
        if (owner is Creature && !Fake && !IsItem && !Instant && !_potion && !_scroll && FeatId < 0 && SpellTable.UserType(world, Spell) == 1)
            _castingLines = CastingLines.Start(world, owner, Spell);
        return true;
    }

    /// <summary>Who identified the spell when its "casting" line was printed (null: the cast prints no lines).</summary>
    Dictionary<uint, bool>? _castingLines;

    float _castSeconds, _recoverySeconds;

    bool StartCast(World world, GameObject owner)
    {
        if (!CanAct(world, owner)) return Lose(world, owner, "interrupted");
        // A target destroyed while the caster conjured: the cast stops as conjuring ends, with nothing spent
        // (cast_provoke selfat: the victim destroyed mid-conjure took no impact).
        if (Target != GameObject.InvalidId && world.Get(Target) == null) return false;
        if (IsItem && owner is Creature user) world.System<Skills.SkillSystem>().BreakStealth(user);
        if (FeatId == NwRules.FeatTurnUndead && owner is Creature featUser
            && !CreatureRules.HasFeat(world, featUser, FeatId)) return false;
        // Measured with a real PC and memorized spells (visual scene defcast): this check happens
        // after conjuring, even with no enemy in melee range. Failure still spends the spell slot.
        if (!Fake && !IsItem && UsesSlot && !Immediate && owner is Creature caster && caster.ActionModes.Contains(ActionModeDefensiveCast))
        {
            int dc = Ruleset.Int(world, "DEFENSIVE_CASTING_BASE_DC", 15) + _info!.SpellLevel;
            bool combatCasting = CreatureRules.HasFeat(world, caster, FeatCombatCasting, ignoreUses: true);
            bool enemyNear = EnemyNear(world, caster);
            // Request 620 (PHB p.140, p.170; tabletop rules): the book's DC is 15 + the spell's level and nothing more (Combat Casting is +4 on the check, which
            // comes to the same as 4 off the DC). The check is still made with no one near, as the original measured (a spell on the defensive is a spell at risk).
            bool book = Combat.ForkClassRules.Pnp(world);
            // Native feedback raises the DC by four near an enemy unless Combat Casting is owned.
            if (book) { if (combatCasting) dc -= 4; }
            else if (!combatCasting && enemyNear) dc += Ruleset.Int(world, "CONCENTRATION_CHECK_MELEE_PENALTY", 4);
            if (!CreatureRules.SkillCheck(world, caster, SkillConcentration, dc))
                return Lose(world, owner, "defensive-casting");
            if (caster.HasPlayer) world.Output?.SendMessage(caster, world.Resources.TlkString(12332));
        }
        // An entangled caster makes one Concentration check against a flat 15 as conjuring ends, for spells that
        // use concentration; failing uses the spell up (nwserver cast_concentration ent*:
        // Concentration -1 cast 2 of 14 level-9 spells, so the spell's level isn't added; Concentration 36 always
        // and a UseConcentration 0 spell always).
        if (!Fake && !IsItem && owner is Creature tangled && SpellTable.UsesConcentration(world, Spell)
            && (EffectQueries.Has(tangled, NwRules.EffectEntangle) || NetWeapon.Hampers(world, tangled))
            && !CreatureRules.SkillCheck(world, tangled, SkillConcentration, EntangledConcentrationDC))
            return Lose(world, owner, "entangled");
        if (!Fake && owner is Creature c && UsesSlot && FailureRoll(world, c))
            return Lose(world, owner, "failure");
        if (!Fake && !Free && owner is Creature deaf && DeafFailure(world, deaf))
            return Lose(world, owner, "deaf");
        // The plane's magic traits (G8 planes): dead, limited, impeded and wild magic.
        var aimedAt = (_info?.Target, _info?.TargetLocation);
        var planar = !Fake && !Free && FeatId < 0 && _info != null && owner is Creature pc
            ? world.System<Rules.ForkPlaneSystem>().Magic.Check(pc, _info, IsItem) : Rules.ForkPlaneMagic.Outcome.Go;
        if (planar == Rules.ForkPlaneMagic.Outcome.Lost) return Lose(world, owner, "failure");
        if (planar == Rules.ForkPlaneMagic.Outcome.Kept) return Lose(world, owner, "failure", spend: false);
        if (_info != null && aimedAt != (_info.Target, _info.TargetLocation)) (Target, TargetLocation) = (_info.Target, _info.TargetLocation);
        // An aura near the caster that disturbs casting (Rules.ForkInterference; PnP only).
        if (!Fake && !Free && !IsItem && owner is Creature disturbed && Rules.ForkInterference.Check(world, disturbed, Rules.ForkInterference.KindSpell, Spell, _info?.SpellLevel ?? 0))
            return Lose(world, owner, "interfered");
        // A psionic static field's surcharge (Rules.ForkPsiSenses.PayStatic; PnP only): unpaid, nothing is spent.
        if (!Free && StaticRefuses(world, owner)) return Lose(world, owner, "catapsi", spend: false);
        // The engine's own pre-cast checks: grappling, costly components, OW_ON_PRECAST (Rules.ForkPreCast; PnP only).
        if (!Fake && !Free && !IsItem && owner is Creature pre && _info != null
            && Rules.ForkPreCast.Check(world, pre, Spell, _info.ClassType, _info.SpellLevel, _info.MetaMagic | AutoMeta(world, owner) | Sudden(world, owner), Target, SpellLikeAbility || _slot?.Kind is SlotKind.Ability or SlotKind.Power) is { } preWhy)
            return Lose(world, owner, preWhy, spend: preWhy is not ("grappledslow" or "components" or "focus" or "pouch" or "matitems" or "celestial" or "alignment" or "abstinence" or "verbal" or "somatic" or "material"));
        if (!Fake && !IsItem && owner is Creature payer && _info != null && Rules.ForkPreCast.On(world))
        {
            if (!Free) Rules.ForkPreCast.Pay(world, payer, Spell, _info.ClassType, Target, SpellLikeAbility || _slot?.Kind is SlotKind.Ability or SlotKind.Power);
            _info.PreCastDone = true;
        }
        Spend(world, owner);
        if (planar == Rules.ForkPlaneMagic.Outcome.Free)
        {
            Refund(world, owner);
            _spent = true;   // nothing more to spend for this cast
            DecrementCharges = false;
        }

        var row = SpellTable.Table(world);
        int anim = SpellTable.CastAnimation(row.Get(Spell, "CastAnim"));
        if (IsItem && world.Get<Item>(ItemId) is { } item)
            anim = ItemRules.IsPotion(item.BaseItem) ? 113 : _scroll ? SpellTable.CastAnimation("out")
                : ItemRules.SpellStyle(item.BaseItem) == ItemRules.SpellItemStyle.CraftedScroll ? 112 : anim;
        float cast = _castSeconds;
        // 用 clip 名而不是动画码：码 23-31 是 CUSTOM3-11，模块可能把它们定义成别的动作（例如攀爬）
        string castClip = SpellTable.CastClip(row.Get(Spell, "CastAnim"));
        if (castClip.Length > 0) world.Output?.PlayAnimationClip(owner, castClip, 1, cast + _recoverySeconds);
        else if (anim >= 0) world.Output?.PlayAnimation(owner, anim, 1, cast + _recoverySeconds);
        // Native Seeker Arrow uses the equipped bow's ordinary shot clip once.
        // Resolve from authoritative equipment at release preparation, so an equip
        // immediately before casting cannot race the client's appearance update.
        // Other attack-style wield families have not yet been measured.
        string attackAnimation = "";
        if (cast > 0 && !IsItem && row.Get(Spell, "CastAnim").Equals("attack", StringComparison.OrdinalIgnoreCase)
            && owner is Creature weaponCaster
            && world.System<Combat.CombatSystem>().Rules is Combat.CreatureCombatRules weaponRules
            && weaponRules.Stats(weaponRules.Weapons(weaponCaster).Main).IsBow)
            attackAnimation = "bowshot";
        var aim = AimPoint(world);
        // Request 688: only a hand release is the caster's own look; a cone or a breath shows the area and stays.
        var look = Themed(owner);
        string castHand = row.Get(Spell, "CastHandVisual");
        if (castHand.StartsWith("vca_out", StringComparison.OrdinalIgnoreCase)) castHand = Look(world, look, "CastHand", castHand);
        world.System<SpellSystem>().Notify("spell-cast", owner, new
        {
            spell = Spell, presentation = _presentationId, target = Target, pos = SpellSystem.Vec(aim), duration = cast, recovery = _recoverySeconds,
            animation = row.Get(Spell, "CastAnim"), attackAnimation, headVfx = row.Get(Spell, "CastHeadVisual"), handVfx = castHand,
            groundVfx = row.Get(Spell, "CastGrndVisual"), sound = row.Get(Spell, "CastSound"), item = ItemId, fake = Fake,
        });
        _flight = 0;
        int pathOverride = Nwnx.Plugins.ObjectPlugin.ProjectilePathOverride(world, owner, Spell);
        string path = SpellTable.ProjectilePath(row.Get(Spell, "ProjType"), pathOverride >= 0 ? pathOverride : ProjectilePathType);
        if (SpellTable.HasProjectile(world, Spell) && (Target != owner.Id || path == "highballistic"))
        {
            var start = world.Get(_emitter)?.Position ?? owner.Position;
            float dist = Vector3.Distance(start, aim);
            _flight = SpellTable.ProjectileFlightTime(dist, path);
            string model = row.Get(Spell, "ProjModel"), flightSound = row.Get(Spell, "ProjSound");
            bool shown = row.GetInt(Spell, "HasProjectile", 0) != 0;
            if (shown && model.Length > 0 && look != null && Rules.ForkSpellThematics.Part(world, look, Rules.ForkSpellThematics.Projectile) >= 0)   // request 688
            {
                model = Rules.ForkSpellThematics.Look(world, look, Rules.ForkSpellThematics.Projectile, "Model", model);
                flightSound = Rules.ForkSpellThematics.Look(world, look, Rules.ForkSpellThematics.Projectile, "Sound", flightSound);
            }
            world.System<SpellSystem>().Notify("spell-projectile", owner, new
            {
                spell = Spell, presentation = _presentationId, target = Target, from = SpellSystem.Vec(start), to = SpellSystem.Vec(aim),
                model, path,
                showModel = shown,
                spawnPoint = row.Get(Spell, "ProjSpwnPoint"), sound = flightSound, orientation = row.Get(Spell, "ProjOrientation"),
                delay = cast, travel = _flight,
            });
        }
        _timer = _timedSpell ? _conjureSeconds + cast - _sinceConjure : cast;
        return true;
    }

    /// <summary>The caster whose Spell Thematics look this cast takes: its own spells, not an item's, a power or a feat (request 688).</summary>
    Creature? Themed(GameObject owner) => !IsItem && !IsPower && FeatId < 0 ? owner as Creature : null;

    /// <summary>The conjuring part's cell in place of the spell's own (request 688).</summary>
    static string Look(World world, Creature? c, string column, string own) =>
        Rules.ForkSpellThematics.Look(world, c, Rules.ForkSpellThematics.Cast, column, own);

    /// <summary>The spell goes off: the impact script runs (after the projectile's flight), or the item is used.</summary>
    void Release(World world, GameObject owner)
    {
        if (_released) return;
        _released = true;
        // Native live-Haste PCM follows the actual release boundary, including an
        // immediate release when Haste moves that boundary into the past.
        if (_presentationId != 0)
            world.System<SpellSystem>().Notify("spell-release", owner, new { spell = Spell, presentation = _presentationId });
        if (Fake || _info == null) return;
        // 架势：施放的是武术架势就把 TOBStanceOne/Two 写掉（原生，替代 PRC 的架势脚本）
        if (!IsItem && owner is Creature stanceCaster)
        {
            OpenWinter.Game.Rules.PrcManeuvers.NoteStanceCast(world, stanceCaster, Spell);
            // 招式：放出去的这一刻算「已消耗」（架势除外，NoteManeuverCast 自己跳过）
            OpenWinter.Game.Rules.PrcManeuvers.NoteManeuverCast(world, stanceCaster, Spell);
        }
        if (OpenWinter.Game.Rules.ForkScry.OldSpell(world, owner as Creature, Spell, world.Get(Target), TargetLocation)) return;
        if (!CastEvent(world, owner)) return;
        // "X casts <spell>" at the release, before the impact's own lines (castlines).
        if (_castingLines != null) CastingLines.Release(world, owner, Spell, _castingLines);
        // A creature ability or a feat (and a form ability) says spells.2da AltMessage as it goes off instead ("X is
        // surrounded by an aura.", "X summons familiar.": castlines3; "000 Polymorph Probe Two uses psionic ability.":
        // polymorphpc2).
        if (!IsItem && (FormAbility || SpellTable.UserType(world, Spell) != 1)) CastingLines.AltMessage(world, owner, Spell);
        var info = _info;
        uint casterId = owner.Id;
        void Impact()
        {
            if (world.Get(casterId) is not { } caster) return;
            if (IsItem)
            {
                if (world.Get<Item>(ItemId) is not { } item || world.Inventory.Owner(item) != caster || ItemProperty == null) return;
                var prop = item.Properties.FirstOrDefault(p => ReferenceEquals(p, ItemProperty))
                    ?? item.Properties.FirstOrDefault(p => p.Type == ItemProperty.Type && p.SubType == ItemProperty.SubType && p.CostTableValue == ItemProperty.CostTableValue);
                if (prop != null) world.Inventory.UseItemProperty(caster, item, prop, Target, info.TargetLocation, DecrementCharges);
                return;
            }
            if (IsPower && caster is Creature mind) Rules.ForkPsionics.Publish(world, mind, _slot!);   // what the power's script reads
            if (!IsPower && _slot is { Kind: SlotKind.Ability, Ability: { } timed } && caster is Creature stunt) Rules.ForkSpellLikeTable.LimitRounds(world, stunt, timed);   // request 733
            if (!IsPower && _slot is { Kind: SlotKind.Ability, Ability.Psionic: true } && caster is Creature psiLike)   // request 600: a psi-like ability's script reads the manifester level
            {
                psiLike.Locals.Ints["OW_PSI_ML"] = info.CasterLevel; psiLike.Locals.Touch("OW_PSI_ML");
                psiLike.Locals.Ints["OW_PSI_LEVEL"] = SpellTable.Innate(world, Spell); psiLike.Locals.Touch("OW_PSI_LEVEL");
            }
            if (IsPower) { info.PowerPoints = _slot!.Points; info.MetaMagic |= Rules.ForkPsionics.MetaWord(_slot.Options); }   // widened, chained, split
            if (IsPower && !Rules.ForkRemoteView.Manifests(world, caster, _slot!)) return;   // 接口 313: through a viewpoint
            if (IsPower) caster = Rules.ForkRemoteView.OntoBody(world, caster, info);   // 接口 328: a power at the sensor itself is the body's
            // Item creation: a spell cast at a blank bottle, scroll or wand makes the item (native; the spell doesn't go off)
            if (!IsPower && !Fake && caster is Creature crafter && world.Get<Item>(Target) is { } blankItem && Rules.ItemCreation.TryCraft(world, crafter, info, blankItem)) return;
            if (!IsPower && !Fake && caster is Creature infuser && world.Get<Item>(Target) is { } instrument && Rules.ForkSpellVessel.TryInfuse(world, infuser, info, instrument)) return;   // request 720
            string? script = IsPower ? _slot!.Script : null;
            // request 722: a copied power runs the script fork_powers gives it, as a power
            string? copied = Copy && !IsPower ? Rules.ForkCastAs.PowerScript(world, Spell) : null;
            if (copied != null)
            {
                script = copied;
                if (caster is Creature copier) Rules.ForkPsionics.PublishCopy(world, copier, info.CasterLevel, info.SpellLevel >= 0 ? info.SpellLevel : SpellTable.Innate(world, Spell), Spell);
            }
            if (world.Get(_emitter) is { IsDestroyed: false } emitter)
            {
                info.Emitter = emitter.Id;
                string tag = Rules.ForkSpellEmitter.Get(world, caster)?.Tag ?? "";
                Rules.ForkSpellEmitter.Used(world, caster);
                // A touch spell is the emitter's to deliver: at once to a target it can reach, else it holds the charge.
                if (SpellTable.Table(world).Get(Spell, "Range").Trim().Equals("T", StringComparison.OrdinalIgnoreCase))
                {
                    Rules.ForkSpellEmitter.Hold(world, emitter, caster, info, script, tag, IsPower);
                    if (world.Get(Target) is { } touched && touched.Area == emitter.Area
                        && (touched == emitter || Vector3.Distance(touched.Position, emitter.Position) <= Rules.ForkSpellEmitter.Reach))
                        Rules.ForkSpellEmitter.Deliver(world, emitter, touched);
                    else if (tag == Combat.ForkStack.DeliverTag) Combat.ForkStack.Delivering(world, emitter, world.Get(Target), Spell);
                    return;
                }
            }
            // Request 735-3: a touch spell the caster holds, for its next unarmed or natural blow.
            if (!Fake && world.Get(_emitter) == null && caster is Creature keeps && Rules.ForkSpellEmitter.Keeps(world, keeps, Spell, Target))
            {
                Rules.ForkSpellEmitter.Hold(world, keeps, keeps, info, script, Rules.ForkSpellEmitter.SelfTag, IsPower);
                return;
            }
            // Share Spells' other half: a spell on "you" put on the partner instead
            using var onto = caster is Creature giver ? Combat.ForkCompanion.Onto(world, giver, info, FeatId, IsPower) : null;
            var cast = onto?.Info ?? info;
            var shared = IsPower && caster is Creature own ? Rules.ForkPsicrystal.Sharing(world, own, cast) : null;
            // request 624: Eldritch Spellweave, Spellblast and Greatreach Blast join the spell to the blast
            if (!IsPower && !Fake && !Cheat && script == null && caster is Creature joined && Rules.ForkEldritchSpell.Cast(world, joined, cast, FullRoundSpontaneous(world, joined))) return;
            if (!IsPower && !Fake && !Cheat && caster is Creature hooked && cast.ClassType != NwRules.ClassInvalid && cast.CastItem == GameObject.InvalidId)   // request 740 (9)
                Rules.ForkAfterCast.Begin(world, hooked, Spell, cast.SpellLevel >= 0 ? cast.SpellLevel : SpellTable.Innate(world, Spell), cast.ClassType, cast.Target, SpellTable.Hostile(world, Spell));
            world.System<SpellSystem>().RunImpact(caster, cast, impactScript: script, power: IsPower || copied != null);
            if (Themed(caster) is { } marked) Rules.ForkSpellThematics.Hit(world, marked, world.Get(Target), cast.TargetLocation);   // request 688
            if (IsPower && (_slot!.Options & (int)Rules.ForkPsionics.Option.Twin) != 0)             // Twin Power: the same power again
                world.System<SpellSystem>().RunImpact(caster, cast, impactScript: script, power: true);
            if (caster is Creature shifter) Rules.ForkForms.BySpell(world, shifter, Spell);   // request 470 item 4: fork_form Spell
            shared?.Invoke();
            Rules.ForkTemplates.MagicUndoes(world, caster, Spell, cast.Target, cast.CasterLevel);   // request 767
            if (caster is Creature sharer) Combat.ForkCompanion.Share(world, sharer, cast, Spell, FeatId);
            if (caster is Creature master) Combat.ForkStack.Share(world, master, cast, Spell, FeatId);
            if (caster is Creature rider) Rules.ForkMountShare.Share(world, rider, cast, Spell, FeatId);   // request 737
        }
        // The original's 1 ms flight (a speed of zero or less) lands in the same update as the release.
        SafeProjectile(world, owner);
        if (_flight > 0.001f) world.AfterAction(_flight, Impact);
        else Impact();
    }

    // ------------------------------------------------------------------ rules

    bool? _staticRefused;

    /// <summary>接口 195: whether a static field stops this power (rolled once a cast; a paid surcharge goes onto the slot).</summary>
    bool StaticRefuses(World world, GameObject owner)
    {
        if (_staticRefused is { } known) return known;
        if (Fake || !IsPower || _slot == null || owner is not Creature c) return false;
        return (_staticRefused = !Rules.ForkPsiSenses.PayStatic(world, c, _slot)).Value;
    }

    /// <summary>
    /// A Spellthief's stolen spell (ForkSpellthief): the held spell this cast uses up, the save DC of the one it was
    /// taken from, and the metamagic it was prepared with. Set together with <see cref="Cheat"/> and <see cref="CasterLevel"/>.
    /// </summary>
    public int StolenId, SaveDc = -1, SlotlessMeta;
    /// <summary>The stolen spell's own level, the level of the slot it sat in, and the class it was taken from.</summary>
    public int StolenLevel = -1, StolenSlotLevel = -1, StolenClass = -1;
    /// <summary>The stolen thing is a spell-like ability: no components, no armour failure.</summary>
    public bool StolenAbility;
    /// <summary>Cast as an immediate action (with <see cref="Instant"/>): it draws no attacks of opportunity.</summary>
    public bool Immediate;
    Rules.ForkSpellthief.Stolen? _stolen;

    void Spend(World world, GameObject owner)
    {
        if (_spent) return;
        _spent = true;
        // The cast reached its commit point: its class is what a later failed Concentration check costs.
        if (!Fake && !IsItem && owner is Creature committed)
            committed.LastCommittedCastClass = _slot?.Kind == SlotKind.Ability ? NwRules.ClassInvalid : _slot?.Class ?? -1;
        // A subscriber can keep the slot (NWNX_ON_DECREMENT_SPELL_COUNT): only a slot really spent is given back later.
        _slotSpent = owner is Creature c && _slot != null && !_polymorphFree && !Rules.ForkCheat.NoCost(c)
            && (Fake || IsItem || FeatId >= 0 || !Rules.ForkRods.PayFromRod(world, c, _slot.Kind, _slot.SpellLevel))   // request 397: a Rod of Absorption pays
            && DecrementEvent(world, c);
        // Request 396: a power was paid for with points; nearby scripts (an aura that drains power points) hear of it.
        if (_slotSpent && !Fake && !IsItem && _slot!.Kind == SlotKind.Power && owner is Creature manifester)
            Nwnx.NwnxEvent.Begin(world, Rules.ForkPsionics.ManifestEvent, manifester)?.Add("SPELL_ID", Spell).Add("POINTS", _slot.Points)
                .Add("CLASS", _slot.Class).Add("CASTERLEVEL", _info?.CasterLevel ?? 0).AddObject("TARGET", Target).Fire();
        if (StolenId > 0 && !Fake && owner is Creature thief) {
            _stolen = Rules.ForkSpellthief.Take(world, thief, StolenId);
            if (_stolen != null) Rules.ForkSpellthief.AbilityUsed(world, thief, _stolen);
        }
        // Request 471: a fork_spellaction row with Uses spends the feat's uses.
        if (!Fake && !IsItem && FeatId < 0 && owner is Creature byRow) Rules.ForkSpellActions.Spend(world, byRow, Spell);
        if (!Fake && FeatId == NwRules.FeatTurnUndead && owner is Creature featUser)
            CreatureRules.AdjustFeatUses(world, featUser, FeatId, -1);
    }

    /// <summary>The spell is lost: the slot is spent and casting stops (unless <paramref name="spend"/> is false:
    /// the slot is kept, or given back if conjuring already ended).</summary>
    bool Lose(World world, GameObject owner, string reason, bool spend = true)
    {
        if (spend) Spend(world, owner);
        else Refund(world, owner);
        if (reason != "concentration") FailedEvent(world, owner, FailReason(reason));
        world.System<SpellSystem>().Notify("spell-interrupted", owner, new { spell = Spell, reason });
        if (owner is Creature { IsPC: true } pc)
            world.Output?.SendMessage(pc, reason switch
            {
                "failure" or "deaf" => "Spell failed!",
                "countered" => "Your spell was countered.",
                "grappled" => "You cannot cast this spell while grappling.",
                "grappledslow" => "你被擒抱住，无法施展施法时间超过一个标准动作的法术。",
                "components" => "You lack the costly components (gold or experience) this spell needs.",
                "focus" => "你身上没有这个法术需要的法器。",
                "matitems" => "你背包里没有这个法术需要的材料物品（可以到奇珍集市买，或在集市改材料规则）。",
                "pouch" => "你身上没有施法材料包（或神术法器圣徽），无法施展有材料成分的法术。",
                "verbal" => "你现在的形态发不出声音，无法施展有言语成分的法术。",
                "somatic" => "你现在的形态做不出施法动作，无法施展有姿势成分的法术。",
                "material" => "你现在的形态拿不了施法材料，无法施展有材料成分的法术。",
                "celestial" => "只有特定的天界生物才能施展这个法术。",
                "alignment" => "你的阵营与这个法术的阵营属性不合，无法施展。",
                "abstinence" => "你身上有属性伤害、吸取或负向等级（或破了节制），无法施展这个需要节制的法术。",
                "defensive-casting" => world.Resources.TlkString(1768),
                "catapsi" => Rules.ForkPsionics.StaticFailed,
                _ => "Spell interrupted.",
            });
        return false;
    }

    void Refund(World world, GameObject owner)
    {
        if (!_spent) return;
        _spent = false;
        if (_slotSpent && owner is Creature c && _slot != null) SpellSlots.Restore(world, c, _slot);
        _slotSpent = false;
        if (_stolen != null && owner is Creature thief) { Rules.ForkSpellthief.GiveBack(world, thief, _stolen); _stolen = null; }
    }

    ActionStatus Interrupt(World world, GameObject owner, string reason)
    {
        // A failed Concentration check doesn't use up the copy being cast: nothing has been spent before the commit
        // point. Instead a plain copy of the spell is taken from the class of the creature's previous committed cast
        // (ConcentrationCost).
        Lose(world, owner, reason, spend: reason != "concentration");
        if (_failedCheck && reason == "concentration" && owner is Creature c) ConcentrationCost(world, c);
        return End(world, owner, ActionStatus.Failed);
    }

    bool _failedCheck;

    /// <summary>
    /// What a failed damage Concentration check costs (nwserver conc_previous: nothing on a creature's first cast, nor
    /// after only interrupted casts; after a completed wizard cast, one plain copy of the spell un-readied; an
    /// empowered copy being cast stays prepared and a plain copy is lost instead, or nothing if there is none). The
    /// class is the one the creature's previous committed cast came from: a preparing class loses one ready copy of the
    /// spell at its normal level with no metamagic, a spontaneous one a use of that level, and after a spell-like
    /// ability the creature's ability of this spell (the last two not measured).
    /// </summary>
    void ConcentrationCost(World world, Creature c)
    {
        int cls = c.LastCommittedCastClass;
        if (cls < 0 || Rules.ForkCheat.NoCost(c)) return;
        if (cls == NwRules.ClassInvalid)
        {
            if (c.SpellAbilities.FirstOrDefault(a => a.Spell == Spell && a.Ready) is { AtWill: false } ability) { ability.Ready = false; Rules.ForkSpellLikeTable.Spent(world, c, ability); }
            return;
        }
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        int level = CreatureRules.SpellLevelFor(world, c, cls, Spell);
        if (ci < 0 || level < 0 || level > 9) return;
        if (CreatureRules.MemorizesSpells(world, cls))
        {
            var list = c.Classes[ci].Memorized[level];
            for (int i = 0; i < list.Count; i++)
                if (list[i].Spell == Spell && list[i].Ready && list[i].Meta == NwRules.MetaNone)
                {
                    list[i] = (list[i].Spell, list[i].Meta, false);
                    return;
                }
            return;
        }
        if (!c.Classes[ci].KnownSpells[level].Contains(Spell)) return;
        int left = CreatureRules.SlotsLeft(world, c, ci, level);
        if (left > 0) c.SpellSlotsLeft[(ci, level)] = left - 1;
    }

    /// <summary>
    /// The spell level a damage Concentration check adds: the spell's level for the class of the creature's previous
    /// committed cast, else its innate level; metamagic doesn't raise it.
    /// </summary>
    int ConcentrationLevel(World world, Creature c)
    {
        if (Rules.ForkEpicSpells.IsEpic(world, Spell)) return Rules.ForkEpicSpells.BookLevel;
        int cls = c.LastCommittedCastClass;
        int level = cls >= 0 && cls != NwRules.ClassInvalid ? CreatureRules.SpellLevelFor(world, c, cls, Spell) : -1;
        return level >= 0 ? level : SpellTable.Innate(world, Spell);
    }

    /// <summary>A hit landed on the caster while this cast is its current action (HitPoints.Damage).</summary>
    public void TookDamage(int damage)
    {
        // Attacks of opportunity the cast itself provokes land as conjuring begins and count too (nwserver
        // cast_provoke: an NPC bandit's cast that drew one was mostly lost).
        if (damage > 0 && (_phase == Phase.Conjure || _startingConjure)) (_hits ??= new()).Add(damage);
    }

    /// <summary>
    /// Every hit taken while conjuring needs its own Concentration check against CONCENTRATION_BASE_DC + that hit's
    /// damage + the spell's level (nwserver cast_concentration: two 25-point hits on Concentration 36 both pass, 20
    /// damage on Concentration 19 lets about 40% of level-1 spells through and 5-15% of level-9 ones; a hit after
    /// conjuring ends never stops the spell). Being disabled ends the spell.
    /// </summary>
    bool Concentrating(World world, GameObject owner)
    {
        if (!CanAct(world, owner)) return false;
        if (_hits == null) return true;
        var hits = _hits;
        _hits = null;
        // Native potion_damage: damage never requests spell concentration for drinking.
        if (_potion || owner is not Creature c || Fake || !SpellTable.UsesConcentration(world, Spell)) return true;
        int level = Math.Max(0, ConcentrationLevel(world, c));
        foreach (int damage in hits)
        {
            int dc = Math.Max(1, Ruleset.Int(world, "CONCENTRATION_BASE_DC", 10) + damage + level);
            if (!CreatureRules.SkillCheck(world, c, SkillConcentration, dc)) { _failedCheck = true; return false; }
        }
        return true;
    }

    /// <summary>Dice (0..n-1) for deafness; tests replace it.</summary>
    public static Func<int, int> Dice = n => Random.Shared.Next(n);

    /// <summary>
    /// Deafness: one verbal spell in five fails (nwserver, parity suite cond_misc deaf.*: 0.73-0.87 of verbal Ray of
    /// Frost and 0.67-0.8 of verbal Light arrived, every somatic-only Lesser Dispel), cheat casts included. Spells
    /// from items and feats are left alone (not measured).
    /// </summary>
    bool DeafFailure(World world, Creature c)
    {
        if (IsPower || IsItem || FeatId >= 0 || !SpellTable.Verbal(world, Spell) || Has(world, c, NwRules.MetaSilent)) return false;
        if (!EffectQueries.Has(c, EffectConstants.Of(world)["EFFECT_TYPE_DEAF"])) return false;
        return Dice(100) < 20;
    }

    /// <summary>Arcane spell failure (arcane classes, somatic spells, not stilled) plus EffectSpellFailure.</summary>
    bool FailureRoll(World world, Creature c)
    {
        int chance = 0;
        var classes = world.Resources.TwoDA("classes");
        bool arcane = _slot != null && _slot.Class != NwRules.ClassInvalid && Progression.ForkVariantEffects.IsArcane(world, c, _slot.Class)
            && !Rules.CreatureRules.ChanneledAsDivine(world, c, _slot.Class, Spell)   // channeled from another list
            || _slot == null && UsesSlot && StolenClass >= 0 && classes.GetInt(StolenClass, "Arcane") != 0;   // an arcane spell a Spellthief stole
        if (arcane && !IsPower && classes.GetInt(_slot?.Class ?? StolenClass, "ASF", 1) != 0 && SpellTable.Somatic(world, Spell) && !Has(world, c, NwRules.MetaStill))
            chance += CreatureRules.ArcaneSpellFailure(world, c, skipArmour: Rules.ForkSpellthief.IgnoresArmourFailure(world, c, _slot?.Class ?? -1) || Rules.ForkMaterial.ColdArcaneFree(world, c, Rules.ForkDescriptorResistance.Descriptors(world, c, Spell)));   // request 580: blue ice, cold spells
        var k = EffectConstants.Of(world);
        int school = SpellTable.School(world, Spell);
        foreach (var e in EffectQueries.Active(c, k["EFFECT_TYPE_SPELL_FAILURE"]))
        {
            bool applies = e.Ints[2] == k["SPELL_FAILURE_TYPE_ARCANE"] ? arcane : e.Ints[1] == SpellTable.SchoolGeneral || e.Ints[1] == school;
            if (applies) chance += e.Ints[0];
        }
        if (!IsPower && SpellTable.Verbal(world, Spell) && !Has(world, c, NwRules.MetaSilent)) chance += Rules.CreatureRules.ForkVerbalFailure(world, c);   // request 765
        chance = Math.Clamp(chance + Rules.CreatureRules.ForkSpellFailure(world, c), 0, 100);
        // Tabletop rules: a fallen class casts none of its spells.
        if (_slot != null && _slot.Class != NwRules.ClassInvalid && !IsPower && classes.GetInt(_slot.Class, "SpellCaster") != 0
            && Rules.ForkFallen.Is(world, c, _slot.Class))
        {
            if (c.IsPC) world.Output?.SendMessage(c, FallenMessage);
            return true;
        }
        // Tabletop rules: a class held to the druid's armour casts no divine spells in metal.
        if (_slot != null && _slot.Class != NwRules.ClassInvalid && !IsPower && classes.GetInt(_slot.Class, "SpellCaster") != 0
            && (!Progression.ForkVariantEffects.IsArcane(world, c, _slot.Class) || Rules.CreatureRules.ChanneledAsDivine(world, c, _slot.Class, Spell))
            && Combat.ForkStack.ArmourStopsSpells(world, c, _slot.Class))
        {
            if (c.IsPC) world.Output?.SendMessage(c, Combat.ForkStack.BlockedMessage(world, c));
            return true;
        }
        return chance > 0 && Random.Shared.Next(100) < chance;
    }

    static bool EnemyNear(World world, Creature c)
    {
        if (c.Area == null) return false;
        float range = Ruleset.Float(world, "CONCENTRATION_CHECK_RANGE", 4f);
        return c.Area.Objects.OfType<Creature>().Any(o => o != c && !o.IsDead
            && Vector3.Distance(o.Position, c.Position) <= range && (world.Factions.IsEnemyOf(o, c) || world.Factions.IsEnemyOf(c, o)));
    }

    /// <summary>Whether an object can act (not dead, stunned, paralysed, asleep, petrified, dazed, knocked down).</summary>
    public static bool CanAct(World world, GameObject o)
    {
        if (o.IsDestroyed || o is Creature { IsDead: true } or Creature { Player.IsAreaLoading: true }) return false;
        if (o is not Creature) return true;
        if (Rules.ForkConditions.Has(o, Rules.ForkConditions.Nauseated)) return false;   // request 647
        var k = EffectConstants.Of(world);
        foreach (var e in o.Effects)
        {
            int t = e.Type;
            if (t == k["EFFECT_TYPE_STUNNED"] || t == k["EFFECT_TYPE_PARALYZE"] || t == k["EFFECT_TYPE_SLEEP"] || t == k["EFFECT_TYPE_PETRIFY"]
                || t == k["EFFECT_TYPE_DAZED"] || t == k["EFFECT_TYPE_CUTSCENE_PARALYZE"] || t == k.Knockdown)
                return false;
        }
        return true;
    }

    static void Face(World world, GameObject o, Vector3 point)
    {
        var d = new Vector2(point.X - o.Position.X, point.Y - o.Position.Y);
        if (d.LengthSquared() < 1e-4f) return;
        o.Facing = MathF.Atan2(d.Y, d.X);
        world.MarkChanged(o);
    }

    static bool Feedback(World world, GameObject owner, string text)
    {
        if (owner is Creature { HasPlayer: true } pc) world.Output?.SendMessage(pc, text);
        return false;
    }
}
