using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>What a creature in a grapple does with each of its attacks; <see cref="Auto"/> hurts what it grabbed, or struggles free of who grabbed it.</summary>
public enum GrappleOption { Auto, Damage, Attack, Escape, Pin, BreakPin, Move, UseTheirWeapon, DrawWeapon, Release }

/// <summary>How a grab differs from the ordinary way of starting a grapple (SRD "Improved Grab", "Constrict").</summary>
public sealed class GrabOptions
{
    /// <summary>The blow already landed: no touch attack.</summary>
    public bool NoTouch;
    public bool NoAoo;
    /// <summary>Holds with the part that hit only: -20 on its checks, and it doesn't count as grappled itself.</summary>
    public bool HoldOnly;
    public int Bonus;
    /// <summary>How many sizes smaller the target has to be (Improved Grab: 1); null is the ordinary limit, up to one size larger.</summary>
    public int? SmallerBy;
    /// <summary>The attack that grabbed: its damage comes with each check won afterwards, instead of a bare hand's.</summary>
    public Item? Weapon;
    /// <summary>Constrict: so many dice of bludgeoning damage more with each check won, and Strength in halves (3 = one and a half).</summary>
    public int ConstrictDice, ConstrictDie, ConstrictStrHalves;
    /// <summary>fork_grab KeepBreath: the holder may still breathe and use spell-like and supernatural abilities (a Concentration check; <see cref="CombatSystem.GrappleBreath"/>).</summary>
    public bool KeepBreath;
    /// <summary>fork_grab Limbs (request 456, 13): how many limbs this grab holds with (a mind flayer's four tentacles); fork_grappleaction's Limbs asks for it.</summary>
    public int Limbs;
    /// <summary>fork_grab Snatch (request 515): hurts a target this many sizes smaller by itself each round; SnatchDice (empty: the weapon's damage) of damage type SnatchType.</summary>
    public int Snatch, SnatchType = 2;
    public string SnatchDice = "";
}

/// <summary>
/// Grappling by the tabletop rules (PHB p.155 "Grapple"; SRD "Improved Grab", "Constrict"), in use when
/// <see cref="ForkManeuvers.Replaces"/> and fork_maneuver.2da has a Grapple row; otherwise <see cref="GrappleSystem"/>'s
/// older one-on-one hold or PRC8's own. Nobody is paralysed or entangled: grappling is a state that the attack, the
/// movement and the armour class each ask about. Started in place of a melee attack (an attack of opportunity that hurts
/// spoils it, then a touch, then opposed grapple checks); after that every main-hand attack of anyone in it is its chosen
/// <see cref="GrappleOption"/> instead, at that attack's bonus, and one that makes no attacks gets one choice a round.
/// Several may hold one creature (four of its size). Both sides carry PRC8's IsGrappled local, which its spell hook
/// answers with the Concentration check (DC 20 + spell level).
/// </summary>
public sealed partial class CombatSystem
{
    sealed class Grappler
    {
        /// <summary>Everyone it is grappling with; true for those it grabbed itself.</summary>
        public readonly Dictionary<uint, bool> Partners = new();
        public uint PinnedBy = GameObject.InvalidId, Target = GameObject.InvalidId;
        public double PinUntil, LastAct, StandardRound = -1;
        public GrappleOption Choice;
        public Vector3? MoveTo;
        public GrabOptions? Grab;
        /// <summary>The one it holds from farther off than usual, and how far in metres (request 710).</summary>
        public uint FarId = GameObject.InvalidId;
        public float Far;
        /// <summary>Who holds it with a field of force (<see cref="ForceGrapple"/>), with the grapple modifier of that hold.</summary>
        public uint ForceBy = GameObject.InvalidId;
        public int ForceBonus;
        /// <summary>Extract (request 513): the one a tentacle is attached to, and how many are (<see cref="CombatSystem.ExtractLocal"/>).</summary>
        public uint AttachedTo = GameObject.InvalidId;
        public int Attached;
    }

    readonly Dictionary<uint, Grappler> _grapples = new();
    const float GrappleReach = 4f;
    const int DamageBludgeoning = 1, DamagePiercing = 2;

    /// <summary>A grapple began (who grabbed, whom), a creature was pinned (by whom, who), or a grapple between two ended (why: escape, release, apart, dead).</summary>
    public event Action<Creature, Creature>? GrappleBegan, GrapplePinned;
    public event Action<Creature, Creature, string>? GrappleEnded;
    /// <summary>Asked just before a grapple that was won begins (holder, held): true keeps it from beginning.</summary>
    public event Func<Creature, Creature, bool>? GrappleBeginning;
    /// <summary>One got out of a grapple or a pin by its own check (the one that held it, the one that got out, whether only the pin ended).</summary>
    public event Action<Creature, Creature, bool>? GrappleEscaped;

    /// <summary>The tabletop grapple of this file is the one in use.</summary>
    public bool GrappleReplaced => ForkClassRules.Pnp(_world) && _world.Pnp(PnpRule.Grapple) && _world.Module.Locals.Ints.GetValueOrDefault(ForkManeuvers.PrcVariable) != 1
        && ForkManeuvers.Lists(_world, ForkManeuvers.Kind.Grapple);

    // ------------------------------------------------------------------ what others ask

    /// <summary>In a grapple at all, on either side.</summary>
    public bool InGrapple(Creature c) => _grapples.Count > 0 && _grapples.TryGetValue(c.Id, out var g) && g.Partners.Count > 0;

    /// <summary>Counts as grappling: in one, and not merely holding on with the limb that hit.</summary>
    public bool IsGrappling(Creature c) => _grapples.Count > 0 && _grapples.TryGetValue(c.Id, out var g) && g.Partners.Count > 0
        && (g.Grab?.HoldOnly != true || g.ForceBy != GameObject.InvalidId);

    public bool GrapplingWith(Creature c, GameObject other) => _grapples.Count > 0 && _grapples.TryGetValue(c.Id, out var g) && g.Partners.ContainsKey(other.Id);

    public IEnumerable<Creature> GrapplePartners(Creature c) =>
        _grapples.TryGetValue(c.Id, out var g) ? g.Partners.Keys.Select(id => _world.Get(id)).OfType<Creature>().ToList() : Enumerable.Empty<Creature>();

    /// <summary>Who holds it immobile, or null.</summary>
    public Creature? PinnedBy(Creature c) =>
        _grapples.Count > 0 && _grapples.TryGetValue(c.Id, out var g) && g.PinnedBy != GameObject.InvalidId && _world.Time < g.PinUntil ? _world.Get(g.PinnedBy) as Creature : null;

    public bool IsPinned(Creature c) => PinnedBy(c) != null;

    /// <summary>The one it has pinned, or null.</summary>
    public Creature? Pinning(Creature c) => GrapplePartners(c).FirstOrDefault(p => PinnedBy(p) == c);

    /// <summary>Who grabbed it: the one pinning it, else the first that started a grapple with it.</summary>
    public Creature? GrappleHolderOf(Creature held) =>
        PinnedBy(held) ?? (_grapples.TryGetValue(held.Id, out var g) ? g.Partners.Where(p => !p.Value).Select(p => _world.Get(p.Key)).OfType<Creature>().FirstOrDefault() : null);

    /// <summary>The first creature it grabbed itself.</summary>
    public Creature? GrappleHeldBy(Creature holder) =>
        _grapples.TryGetValue(holder.Id, out var g) ? g.Partners.Where(p => p.Value).Select(p => _world.Get(p.Key)).OfType<Creature>().FirstOrDefault() : null;

    /// <summary>A grappling creature loses its Dexterity bonus against everyone it isn't grappling.</summary>
    public bool GrappleDeniesDex(Creature target, GameObject attacker) => IsGrappling(target) && !GrapplingWith(target, attacker);

    /// <summary>A pinned creature: -4 AC against everyone but the one pinning it.</summary>
    public int GrappleArmor(Creature target, GameObject attacker) => (PinnedBy(target) is { } by && by != attacker ? -4 : 0) + EmbraceArmor(target, attacker);

    /// <summary>A grappling creature doesn't move on its own (the Move option drags everyone along).</summary>
    public static bool GrappleRoots(World w, Creature c) => w.System<CombatSystem>().IsGrappling(c);

    int GrappleSize(Creature c) => CreatureRules.CreatureSize(_world, c);
    /// <summary>Sizes a powerful build adds where being larger helps: the check, whom it can grapple, and whether an Improved Grab can take it.</summary>
    int GrappleStep(Creature c) => ForkBodyMods.SizeStep(_world, c, ForkBodyMods.Grapple);

    Creature? Largest(IEnumerable<Creature> some) => some.OrderByDescending(GrappleSize).FirstOrDefault();

    /// <summary>What a script adds to a creature's grapple checks: to all of them, to those it struggles free with, to those made against it.</summary>
    public const string BonusLocal = "OW_GRAPPLE_BONUS", EscapeLocal = "OW_GRAPPLE_ESCAPE", ResistLocal = "OW_GRAPPLE_RESIST";
    /// <summary>1: this creature's hits start no grapple (Improved Grab and the like are a choice). 1: it holds with the limb that hit where its fork_grab row leaves the choice (HoldOnly 2).</summary>
    public const string GrabOffLocal = "OW_GRAB_OFF", GrabHoldLocal = "OW_GRAB_HOLD";
    /// <summary>
    /// Creature locals: constriction dice like 2d6 for a grab it has anyway (OW_GRAB or a fork_grab row), over the row's
    /// own, and the Strength that goes with them in halves, as fork_grab's ConstrictStr.
    /// </summary>
    public const string ConstrictLocal = "OW_CONSTRICT", ConstrictStrLocal = "OW_CONSTRICT_STR";

    /// <summary>
    /// The grapple check's modifier: base attack bonus, Strength, the special size modifier (4 a size from Medium, -16 to
    /// +16), Improved Grapple +4, what a script set (<see cref="BonusLocal"/>...) and fork_grapplemod.2da: rows a creature
    /// matches add Check always, Escape when it struggles free, Resist when the check is made against it. A row is matched
    /// by Feat, Race and Class (each that is filled in; at least one), MinLevel in that class, ArmorMax (0 no armour, 1
    /// light at most), and the opponent <paramref name="foe"/>: FoeSizeMin sizes larger than the creature at least,
    /// FoeSize its size category at least. PerLevel n multiplies the row's numbers by the class level / n. Dice like 1d6
    /// (SmallDice for a creature smaller than Medium) of DamageType, 2 piercing if empty, more when it deals damage in a
    /// grapple: armor spikes.
    /// </summary>
    public int GrappleBonus(Creature c, bool escaping = false, bool resisting = false, Creature? foe = null)
    {
        int m = CreatureRules.BaseAttackBonus(_world, c) + CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr)
            + Math.Clamp(4 * (GrappleSize(c) + GrappleStep(c) - MediumSize), -16, 16) + (ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedGrapple) ? 4 : 0)
            + ForkClassRules.AbilityCheckPenalty(c) + ForkBodyMods.Bonus(_world, c, ForkBodyMods.Grapple, resisting)
            + (resisting ? OpenWinter.Game.Rules.ForkBonuses.ToResist(_world, c, ForkBodyMods.Grapple) : 0)
            + (resisting ? ShieldWard(c) : 0) + OpenWinter.Game.Rules.ForkRelicEffects.Grapple(_world, c);   // request 651
        var locals = c.Locals.Ints;
        m += locals.GetValueOrDefault(BonusLocal) + (escaping ? locals.GetValueOrDefault(EscapeLocal) : 0) + (resisting ? locals.GetValueOrDefault(ResistLocal) : 0);
        var t = _world.Resources.TwoDA("fork_grapplemod");
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!GrappleRowApplies(t, i, c, foe, out int times)) continue;
            m += times * (t.GetInt(i, "Check", 0) + (escaping ? t.GetInt(i, "Escape", 0) : 0) + (resisting ? t.GetInt(i, "Resist", 0) : 0));
        }
        if (_grapples.TryGetValue(c.Id, out var g) && g.Grab is { } grab && g.Partners.Count > 0)
            m += grab.Bonus + locals.GetValueOrDefault(OpenWinter.Game.Rules.ForkTemplates.GrabBonusLocal) - HoldPenalty(c, grab);   // the template's GrabBonus: only in a grab it began
        return m;
    }

    bool GrappleRowApplies(OpenWinter.Aurora.Formats.TwoDA t, int i, Creature c, Creature? foe, out int times)
    {
        times = 1;
        int feat = t.GetInt(i, "Feat", -1), race = t.GetInt(i, "Race", -1), cls = t.GetInt(i, "Class", -1);
        if (feat < 0 && race < 0 && cls < 0 || feat >= 0 && !HasFeat(c, feat) || race >= 0 && c.Race != race) return false;
        if (t.GetInt(i, "Rage", 0) == 1 && !ForkRage.Raging(c)) return false;   // request 416 (1): only while raging
        if (cls >= 0)
        {
            int level = CreatureRules.ClassLevel(c, cls);
            if (level < Math.Max(1, t.GetInt(i, "MinLevel", 1))) return false;
            if (t.GetInt(i, "PerLevel", 0) is > 0 and var per) times = level / per;
        }
        if (t.GetInt(i, "ArmorMax", -1) is >= 0 and var armor && CreatureRules.ArmourBaseAC(_world, c) > (armor == 0 ? 0 : LightArmorAc)) return false;
        int larger = t.GetInt(i, "FoeSizeMin", 0), size = t.GetInt(i, "FoeSize", 0);
        if (larger > 0 && (foe == null || GrappleSize(foe) - GrappleSize(c) < larger)) return false;
        if (size > 0 && (foe == null || GrappleSize(foe) < size)) return false;
        return true;
    }

    /// <summary>The heaviest base armour bonus that still is light armour (padded 1, leather 2, studded leather and hide 3).</summary>
    const int LightArmorAc = 3;

    /// <summary>
    /// What holding with the limb that hit alone costs the grapple checks: 20, less what the holder's fork_grapplemod rows
    /// take off in HoldOnly (Multigrab 10, Greater Multigrab 20).
    /// </summary>
    int HoldPenalty(Creature c, GrabOptions? grab)
    {
        if (grab?.HoldOnly != true) return 0;
        int off = 0;
        var t = _world.Resources.TwoDA("fork_grapplemod");
        if (t.ColumnIndex("HoldOnly") >= 0)
            for (int i = 0; i < t.RowCount; i++)
                if (t.GetInt(i, "HoldOnly", 0) is > 0 and var less && GrappleRowApplies(t, i, c, null, out _)) off += less;
        return Math.Max(0, 20 - off);
    }

    /// <summary>How much room a grappler takes of the four that fit around a target: half if smaller, two if a size larger, four beyond.</summary>
    float GrappleRoom(Creature grappler, Creature target) => (GrappleSize(grappler) - GrappleSize(target)) switch { < 0 => 0.5f, 0 => 1, 1 => 2, _ => 4 };

    /// <summary>Why a grapple can't be started on this target, or null.</summary>
    public string? GrappleRefusal(Creature c, Creature target, GrabOptions? grab = null)
    {
        if (c == target || target.Area == null || target.Area != c.Area || HitPoints.IsDead(target)) return "You can't do that to this target.";
        if (ForceHolds(c, target)) return "You already hold it.";
        if (ForkTimeStop.HeldFrom(target, c)) return ForkTimeStop.Refusal;
        if (ForkCannotTarget.Barred(target, c)) return ForkCannotTarget.Refusal;
        if (InGrapple(c)) return "You are already grappling.";
        if (grab?.SmallerBy is { } by ? GrappleSize(target) + GrappleStep(target) > GrappleSize(c) + GrappleStep(c) - by : GrappleSize(target) > GrappleSize(c) + GrappleStep(c) + 1) return "The target is too large.";
        // PRC8's own grapple has one of them: the two never hold the same creature.
        foreach (var x in new[] { c, target })
            if (!InGrapple(x) && x.Locals.Ints.GetValueOrDefault(GrappleSystem.PrcLocal) != 0 && !x.Locals.Ints.ContainsKey(GrappleSystem.PrcMarkLocal)) return "The target is already held.";
        float room = GrappleRoom(c, target);
        if (_grapples.TryGetValue(target.Id, out var g))
            foreach (var (id, started) in g.Partners)
                if (!started && id != g.ForceBy && _world.Get(id) is Creature other) room += GrappleRoom(other, target);
        return room > 4 ? "There is no room to grab the target." : null;
    }

    // ------------------------------------------------------------------ starting and ending

    /// <summary>
    /// Starts a grapple in place of an attack: the target's attack of opportunity (none with Improved Grapple; one that
    /// hurts spoils the try), a melee touch, then opposed grapple checks; won, the two are grappling and the target takes
    /// a bare hand's damage. Joining a grapple already going on draws no attack and needs no touch.
    /// </summary>
    public bool GrappleAttempt(Creature c, Creature target, int penalty = 0, float swing = 1f, GrabOptions? grab = null)
    {
        var how = TakeScripted();
        if (!GrappleReplaced || GrappleRefusal(c, target, grab) is not null) return false;
        bool joining = Wrestled(target), sure = joining || grab?.NoTouch == true || how?.NoTouch == true;
        bool provokes = !joining && grab?.NoAoo != true && how?.NoAoo != true && !ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedGrapple) && Threatens(target, c);
        BeginHostility(c, target);
        if (provokes && AttackOfOpportunity(target, c) is { Dealt: > 0 })
        {
            TellBoth(c, target, "Grapple: the attack of opportunity spoils the attempt.");
            return false;
        }
        if (HitPoints.IsDead(c) || HitPoints.IsDead(target) || !CanAttack(c)) return false;
        if (!sure)
        {
            var a = Rules.Context(c, target, null, false, Dice);
            a.Penalty = penalty;
            int bonus = Rules.AttackBonus(a), armor = TouchArmor(a), roll = Dice.Roll(20);
            bool touched = roll == 20 || roll != 1 && roll + bonus >= armor;
            if (touched && Rules.Concealment(a) is var pct and > 0 && Dice.Roll(100) <= pct) touched = false;
            ShowStrike(a, touched, roll, bonus, armor, swing);
            CreatureRules.UseUpNextArmor(_world, target, c);
            if (!touched) { TellBoth(c, target, "Grapple: the touch misses."); return false; }
        }
        int my = GrappleBonus(c, foe: target) + ForkOnceBonus.TakeNext(_world, c, "GRAPPLE", target) - penalty + (how?.Bonus ?? 0) + (grab == null ? 0 : grab.Bonus - HoldPenalty(c, grab));
        if (!WinsOpposed(my, GrappleBonus(target, resisting: true, foe: c), out int mine, out int theirs, c, target, OpenWinter.Game.Rules.ForkOnceBonus.Attack))
        {
            TellBoth(c, target, $"Grapple failed ({mine} vs. {theirs}).");
            return false;
        }
        if (GrappleRefused(c, target))
        {
            TellBoth(c, target, $"Grapple failed ({mine} vs. {theirs}).");
            return false;
        }
        var g = Link(c, target, grab);
        TellBoth(c, target, $"Grapple: grabbed ({mine} vs. {theirs}).");
        // A grab that held does no more harm by itself, unless it constricts.
        if (grab == null || grab.ConstrictDice > 0) GrappleHurt(c, target, g, grabbing: grab != null);
        return true;
    }

    /// <summary>What hit, for fork_grab's Hit column (a sum): a natural weapon, a bare hand, a light weapon, a one-handed weapon.</summary>
    public const int HitNatural = 1, HitUnarmed = 2, HitLight = 4, HitOneHanded = 8;

    /// <summary>Which of fork_grab's Hit kinds a melee blow was; 0 for a two-handed weapon.</summary>
    public int GrabHitKind(Creature attacker, Item? weapon, bool creatureWeapon) =>
        weapon != null && NaturalWeapons.IsUnarmedStrike(_world, weapon) ? HitUnarmed : creatureWeapon || NaturalWeapons.Is(weapon) ? HitNatural : weapon == null ? HitUnarmed
        : ForkWeapons.GripOf(_world, attacker, weapon) switch { ForkSunder.Grip.Light => HitLight, ForkSunder.Grip.OneHanded => HitOneHanded, _ => 0 };

    /// <summary>
    /// Improved Grab: an attack that hurt starts a grapple as a free action, with no attack of opportunity and no touch,
    /// on a creature at least a size smaller. Who has it: the local OW_GRAB = 1 (natural weapons), or a row of
    /// fork_grab.2da: Hit (which blows start it, a sum of 1 natural weapon, 2 bare hand, 4 light weapon, 8 one-handed
    /// weapon; 1 when empty), HoldOnly (1 always holds with the limb that hit, 2 when the creature's local OW_GRAB_HOLD is
    /// 1), SmallerBy (-1: the ordinary size limit), Bonus, Constrict as dice like 2d6, ConstrictStr in halves of Strength.
    /// The table's rows name who the way fork_bodymod.2da's do (Feat, Race, Class, Appearance: the bears, the great cats,
    /// the wyvern), and a row with Trip 1 is the wolf's bite instead: a free trip, no touch, nothing provoked, no trip back.
    /// The local OW_GRAB_OFF = 1 keeps a creature from grabbing.
    /// </summary>
    public bool ImprovedGrab(Creature attacker, Creature target, Item? weapon, int hit = HitNatural)
    {
        if (hit == 0 || attacker.Locals.Ints.GetValueOrDefault(GrabOffLocal) == 1 || !GrabTriggers(attacker, weapon, hit)) return false;
        if (GrabRow(attacker, trip: true, hit, weapon) >= 0 && !HasKnockdown(target) && !InGrapple(attacker)) { TripOnHit(attacker, target); return false; }
        if (GrabOf(attacker, hit, weapon) is not { } grab) return false;
        grab.Weapon = hit == HitNatural ? weapon : null;
        bool held = GrappleAttempt(attacker, target, 0, 1f, grab);
        // Grabbing with the hand that holds a one-handed weapon lets the weapon go (Scorpion's Grasp; HoldOnly 1 keeps hold with the other hand).
        if (held && hit == HitOneHanded && !grab.HoldOnly && weapon != null && !weapon.IsDestroyed) Disarm(attacker, weapon);
        // A grapple begun with a weapon in hand makes no check to hurt that round (Sandstorm, Scorpion's Grasp).
        if (held && hit is HitLight or HitOneHanded) { attacker.Locals.Floats[NoGrappleHurtLocal] = (float)(_world.Time + RoundSeconds); attacker.Locals.Touch(NoGrappleHurtLocal); }
        return held;
    }

    /// <summary>Creature local float: game time until which it makes no grapple check to hurt (it began the grapple with a weapon in hand).</summary>
    public const string NoGrappleHurtLocal = "OW_GRAPPLE_NOHURT";

    /// <summary>Item local int on a creature weapon (request 339): 1 = this natural weapon is the one whose hit starts the grab or trip.</summary>
    public const string GrabTriggerLocal = "OW_GRAB_TRIGGER";

    /// <summary>
    /// Whether this blow may start the grab: for a natural weapon, when the creature has any natural weapon in its slots
    /// marked <see cref="GrabTriggerLocal"/>, only a marked one; otherwise (none marked) any, as before.
    /// </summary>
    bool GrabTriggers(Creature attacker, Item? weapon, int hit)
    {
        if (weapon != null && weapon.Locals.Ints.ContainsKey(NaturalWeapons.RakeMark)) return false;   // a rake claw (request 340)
        if (hit != HitNatural || Creature is not { } rules) return true;
        var slots = rules.Weapons(attacker).CreatureWeapons;
        if (!slots.Any(i => i.Locals.Ints.GetValueOrDefault(GrabTriggerLocal) == 1) && !NaturalWeapons.GrabMarked(_world, attacker)) return true;
        return weapon != null && weapon.Locals.Ints.GetValueOrDefault(GrabTriggerLocal) == 1;
    }

    /// <summary>The grab of a creature whose script asks for a grapple after its own attack hit: its fork_grab row, or a bare one.</summary>
    public GrabOptions GrabAsked(Creature c)
    {
        if (GrabRow(c, trip: false, 0, null, true) >= 0 && GrabOf(c, HitNatural, null, true) is { } grab) return grab;
        var bare = new GrabOptions { NoTouch = true, NoAoo = true };
        if (c.Locals.Ints.GetValueOrDefault(ForkClassRules.GrabLocal) == 1) Constricting(c, bare);
        return bare;
    }

    GrabOptions? GrabOf(Creature c, int hit = HitNatural, Item? weapon = null, bool anyWeapon = false)
    {
        var t = _world.Resources.TwoDA("fork_grab");
        if (GrabRow(c, trip: false, hit, weapon, anyWeapon) is >= 0 and var i)
        {
            int hold = t.GetInt(i, "HoldOnly", 0), by = t.GetInt(i, "SmallerBy", 1);
            var grab = new GrabOptions { NoTouch = true, NoAoo = true, HoldOnly = hold == 1 || hold == 2 && c.Locals.Ints.GetValueOrDefault(GrabHoldLocal) == 1,
                SmallerBy = by < 0 ? null : by, Bonus = t.GetInt(i, "Bonus", 0), ConstrictStrHalves = t.GetInt(i, "ConstrictStr", 0), KeepBreath = t.GetInt(i, "KeepBreath", 0) == 1, Limbs = t.GetInt(i, "Limbs", 0),
                Snatch = t.GetInt(i, "Snatch", 0), SnatchType = t.GetInt(i, "SnatchType", 2), SnatchDice = t.Get(i, "SnatchDice") is { Length: > 0 } sd && sd != "****" ? sd : "" };
            if (ConstrictOf(BySize(t.Get(i, "Constrict"), c.Size)) is var (n, die)) (grab.ConstrictDice, grab.ConstrictDie) = (n, die);
            Constricting(c, grab);
            return grab;
        }
        if (hit != HitNatural || c.Locals.Ints.GetValueOrDefault(ForkClassRules.GrabLocal) != 1) return null;
        var own = new GrabOptions { NoTouch = true, NoAoo = true, SmallerBy = 1 };
        Constricting(c, own);
        return own;
    }

    /// <summary>Constrict "1d3/1d4/1d6/1d8/2d6" (request 707): the dice by the grabber's size, tiny to huge.</summary>
    static string BySize(string spec, int size) => spec.Split('/') is { Length: > 1 } by ? by[Math.Clamp(size - 1, 0, by.Length - 1)] : spec;

    static (int Count, int Die)? ConstrictOf(string spec)
    {
        var dice = spec.Trim().ToLowerInvariant().Split('d');
        return dice.Length == 2 && int.TryParse(dice[0], out int n) && int.TryParse(dice[1], out int die) && n > 0 && die > 0 ? (n, die) : null;
    }

    /// <summary>The creature's own constriction (<see cref="ConstrictLocal"/>), when it names dice, in place of the grab's.</summary>
    static void Constricting(Creature c, GrabOptions grab)
    {
        if (ConstrictOf(c.Locals.Strings.GetValueOrDefault(ConstrictLocal) ?? "") is not var (n, die)) return;
        (grab.ConstrictDice, grab.ConstrictDie) = (n, die);
        grab.ConstrictStrHalves = c.Locals.Ints.GetValueOrDefault(ConstrictStrLocal);
    }

    bool GrappleRefused(Creature c, Creature target)
    {
        if (GrappleEvent("OW_ON_GRAPPLE_BEGIN", c, target)?.Before() == true) return true;
        if (GrappleBeginning == null) return false;
        foreach (Func<Creature, Creature, bool> ask in GrappleBeginning.GetInvocationList()) if (ask(c, target)) return true;
        return false;
    }

    /// <summary>The creature's first row of fork_grab.2da: its grab, or its trip on a hit.</summary>
    /// <summary>The creature's first fork_grab row of the kind, among those that start on a blow of <paramref name="hit"/> (0: any).</summary>
    /// <summary>A row's Weapon (a BaseItem number; empty follows Hit) lets only a blow with a weapon of that base item start it (the dragon's bite); <paramref name="anyWeapon"/> skips that.</summary>
    int GrabRow(Creature c, bool trip, int hit = 0, Item? weapon = null, bool anyWeapon = false)
    {
        var t = _world.Resources.TwoDA("fork_grab");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Trip", 0) == 1 == trip && (hit == 0 || (t.GetInt(i, "Hit", HitNatural) & hit) != 0) && ForkBodyMods.Fits(_world, t, i, c)
                && (anyWeapon || t.GetInt(i, "Weapon", -1) < 0 || weapon != null && weapon.BaseItem == t.GetInt(i, "Weapon", -1))) return i;
        return -1;
    }

    /// <summary>The grapple <paramref name="holder"/> has on <paramref name="held"/> lasts while they are within so many metres.</summary>
    public void HoldFrom(Creature holder, Creature held, float metres)
    {
        if (!_grapples.TryGetValue(holder.Id, out var g) || !g.Partners.ContainsKey(held.Id)) return;
        g.FarId = held.Id;
        g.Far = Math.Max(GrappleReach, metres);
    }

    Grappler Link(Creature c, Creature target, GrabOptions? grab)
    {
        if (!_grapples.TryGetValue(c.Id, out var g)) _grapples[c.Id] = g = new Grappler { LastAct = _world.Time };
        if (!_grapples.TryGetValue(target.Id, out var h)) _grapples[target.Id] = h = new Grappler { LastAct = _world.Time };
        g.Partners[target.Id] = true;
        h.Partners[c.Id] = false;
        g.Grab = grab;
        g.Target = target.Id;
        if (g.FarId == target.Id) g.FarId = GameObject.InvalidId;
        if (c.Locals.Ints.GetValueOrDefault(ExtractLocal) > 0 && g.AttachedTo != target.Id) { g.AttachedTo = target.Id; g.Attached = 1; }   // the first tentacle goes on the head
        foreach (var x in new[] { c, target })
        {
            if (!IsGrappling(x)) continue;
            x.Locals.Ints[GrappleSystem.PrcLocal] = 1;
            x.Locals.Ints[GrappleSystem.PrcMarkLocal] = 1;
            Movement.Stop(x);
        }
        GrappleBegan?.Invoke(c, target);
        GrappleEvent("OW_ON_GRAPPLE_BEGIN", c, target)?.After();
        return g;
    }

    void Unlink(uint a, uint b, string why)
    {
        foreach (var (x, y) in new[] { (a, b), (b, a) })
        {
            if (!_grapples.TryGetValue(x, out var g)) continue;
            g.Partners.Remove(y);
            if (g.AttachedTo == y) { g.AttachedTo = GameObject.InvalidId; g.Attached = 0; }
            if (g.PinnedBy == y) g.PinnedBy = GameObject.InvalidId;
            if (g.ForceBy == y)
            {
                g.ForceBy = GameObject.InvalidId;
                if (_world.Get(x) is Creature freed) ForgetForce(freed);
            }
            if (g.Partners.Count > 0) continue;
            _grapples.Remove(x);
            if (_world.Get(x) is Creature c && c.Locals.Ints.Remove(GrappleSystem.PrcMarkLocal)) c.Locals.Ints.Remove(GrappleSystem.PrcLocal);
        }
        if (_world.Get(a) is not Creature ca || _world.Get(b) is not Creature cb) return;
        GrappleEnded?.Invoke(ca, cb, why);
        GrappleEvent("OW_ON_GRAPPLE_END", ca, cb)?.Add("REASON", why).Fire();
    }

    /// <summary>Out of every grapple it is in.</summary>
    public void EndGrapple(Creature c, string why = "release")
    {
        if (!_grapples.TryGetValue(c.Id, out var g)) return;
        foreach (uint other in g.Partners.Keys.ToList()) Unlink(c.Id, other, why);
        _grapples.Remove(c.Id);
        if (c.Locals.Ints.Remove(GrappleSystem.PrcMarkLocal)) c.Locals.Ints.Remove(GrappleSystem.PrcLocal);
    }

    /// <summary>Lets go of everyone it grabbed itself (a free action); those that grabbed it keep their hold.</summary>
    public void ReleaseGrapple(Creature c)
    {
        if (!_grapples.TryGetValue(c.Id, out var g)) return;
        foreach (var (id, started) in g.Partners.ToList())
        {
            if (!started) continue;
            if (_world.Get(id) is Creature held) { ForkManeuvers.Tell(_world, held, "Your opponent lets you go."); ForkManeuvers.Tell(_world, c, "You let your opponent go."); }
            Unlink(c.Id, id, "release");
        }
    }

    // ------------------------------------------------------------------ choosing

    /// <summary>
    /// What it does with its attacks from now on (until it chooses again); letting go happens at once. False when it
    /// isn't in a grapple.
    /// </summary>
    public bool ChooseGrapple(Creature c, GrappleOption option, Vector3? spot = null, Creature? target = null)
    {
        if (!_grapples.TryGetValue(c.Id, out var g) || g.Partners.Count == 0) return false;
        if (option == GrappleOption.Release) { ReleaseGrapple(c); return true; }
        g.Choice = option;
        if (option == GrappleOption.Move) g.MoveTo = spot ?? g.MoveTo;
        if (target != null && g.Partners.ContainsKey(target.Id)) g.Target = target.Id;
        ForkManeuvers.Tell(_world, c, option switch
        {
            GrappleOption.Damage => "Grapple: you will hurt your opponent.",
            GrappleOption.Attack => "Grapple: you will attack with a light weapon.",
            GrappleOption.Escape => "Grapple: you will struggle free.",
            GrappleOption.Pin => "Grapple: you will pin your opponent.",
            GrappleOption.BreakPin => "Grapple: you will break your ally's pin.",
            GrappleOption.Move => g.MoveTo == null ? "Grapple: choose a spot to move to." : "Grapple: you will drag the grapple along.",
            GrappleOption.UseTheirWeapon => "Grapple: you will turn your opponent's weapon on them.",
            GrappleOption.DrawWeapon => "Grapple: you will draw a light weapon.",
            _ => "Grapple: you will act as seems best.",
        });
        return true;
    }

    public GrappleOption GrappleChoice(Creature c) => _grapples.TryGetValue(c.Id, out var g) ? g.Choice : GrappleOption.Auto;

    // ------------------------------------------------------------------ a turn

    /// <summary>A planned attack of a grappling creature: its choice instead (no off-hand attacks, no attacks of opportunity).</summary>
    bool TakeGrapple(Creature c, PlannedAttack planned, float swing)
    {
        if (planned.Rake) return false;   // a rake claw is a real blow (request 340), not a grapple action
        if (_grapples.Count == 0 || !_grapples.TryGetValue(c.Id, out var g) || !IsGrappling(c)) return false;
        _strikes.Remove(c.Id);
        if (planned.OffHand || planned.OpportunityTarget != GameObject.InvalidId) return true;
        var s = State(c);
        if (g.StandardRound >= 0 && g.StandardRound == s.RoundStart) return true;   // the round went on a standard action
        GrappleTurn(c, g, planned.Penalty, swing, first: planned.Penalty == 0 && !planned.Extra, s.RoundStart);
        return true;
    }

    /// <summary>One choice carried out now, as with an attack at this penalty (0: the round's first). False when it isn't in a grapple.</summary>
    public bool GrappleAct(Creature c, int penalty = 0)
    {
        if (!_grapples.TryGetValue(c.Id, out var g) || g.Partners.Count == 0) return false;
        GrappleTurn(c, g, penalty, 1f, first: penalty == 0);
        return true;
    }

    /// <summary>Carries out one choice. <paramref name="first"/>: the round's first attack, which a standard action (moving, Escape Artist) takes with all the rest.</summary>
    void GrappleTurn(Creature c, Grappler g, int penalty, float swing, bool first, double round = -1)
    {
        g.LastAct = _world.Time;
        var option = g.Choice;
        bool started = g.Partners.Values.Any(v => v);
        Creature? pinner = PinnedBy(c), foe = pinner ?? (g.Partners.ContainsKey(g.Target) ? _world.Get(g.Target) as Creature : null)
            ?? GrappleHeldBy(c) ?? GrapplePartners(c).FirstOrDefault();
        if (foe == null) return;
        // Swallow Whole (request 231): what it grabbed, on its own first choice of the round.
        if (option == GrappleOption.Auto && pinner == null && first && g.Partners.GetValueOrDefault(foe.Id) && TrySwallow(c, foe, penalty)) return;
        // Extract (request 513): the tentacles of what it holds, on its own first choice of the round.
        if (option == GrappleOption.Auto && pinner == null && first && g.Partners.GetValueOrDefault(foe.Id) && TryExtract(c, foe, penalty)) return;
        // A field of force is out of reach: all that can be done about it is to struggle free.
        bool force = foe.Id == g.ForceBy || g.ForceBy != GameObject.InvalidId && option == GrappleOption.Move;
        if (force) option = GrappleOption.Escape;
        else if (g.Grab?.HoldOnly == true) option = GrappleOption.Damage;
        else if (pinner != null) option = GrappleOption.Escape;   // all a pinned creature can do
        else if (option == GrappleOption.Auto)
            option = !started ? GrappleOption.Escape
                : SnatchHolds(c, g, foe) ? GrappleOption.Damage
                : !c.IsPC && !IsPinned(foe) && GrappleBonus(c, foe: foe) >= GrappleBonus(foe, resisting: true, foe: c) ? GrappleOption.Pin : GrappleOption.Damage;
        // Pinning someone leaves no hand for a weapon, for getting out of another's hold or for anyone else.
        if (Pinning(c) != null && option is GrappleOption.Attack or GrappleOption.Escape or GrappleOption.BreakPin or GrappleOption.DrawWeapon) option = GrappleOption.Damage;
        if (!force)
        {
            State(c).SwingTarget = foe.Id;
            State(c).LastSwingAt = _world.Time;
        }
        BeginHostility(c, foe);
        switch (option)
        {
            case GrappleOption.Attack: GrappleStrike(c, foe, GrappleWeapon(c), penalty, swing); break;
            case GrappleOption.Escape:
                if (GrappleEscape(c, penalty, standard: first, out bool usedSkill) is var _ && usedSkill) g.StandardRound = round;
                break;
            case GrappleOption.Pin: GrapplePin(c, g, foe, penalty); break;
            case GrappleOption.BreakPin: GrappleBreakPin(c, g, foe, penalty); break;
            case GrappleOption.Move:
                if (!first) break;
                g.StandardRound = round;
                GrappleMove(c, g, penalty);
                break;
            case GrappleOption.UseTheirWeapon:
                if (Creature?.Weapons(foe).Main is { } theirs && !NaturalWeapons.Is(theirs) && ForkWeapons.GripOf(_world, foe, theirs) == ForkSunder.Grip.Light)
                {
                    if (GrappleCheck(c, foe, penalty, 0, out int mine, out int against)) GrappleStrike(c, foe, theirs, penalty, swing);
                    else TellBoth(c, foe, $"Grapple: the weapon stays put ({mine} vs. {against}).");
                }
                else GrappleDamage(c, g, foe, penalty);
                break;
            case GrappleOption.DrawWeapon: GrappleDraw(c, g, foe, penalty, swing); break;
            default: GrappleDamage(c, g, foe, penalty); break;
        }
    }

    bool GrappleCheck(Creature c, Creature foe, int penalty, int bonus, out int mine, out int theirs) =>
        ForkFreeMove.Has(_world, foe) && !ForkFreeMove.Has(_world, c) ? Lost(out mine, out theirs) :   // 563-15: freedom of movement wins every check against a grapple
        WinsOpposed(GrappleBonus(c, foe: foe) + ForkOnceBonus.TakeNext(_world, c, "GRAPPLE", foe) - penalty + bonus, Against(foe, c), out mine, out theirs, c, foe, OpenWinter.Game.Rules.ForkOnceBonus.Attack);

    /// <summary>What it may strike with in a grapple: a light weapon in hand, a natural weapon, or a bare hand.</summary>
    Item? GrappleWeapon(Creature c)
    {
        if (Creature is not { } r) return null;
        var (main, _, natural) = r.Weapons(c);
        if (main != null && (NaturalWeapons.Is(main) || (ForkWeapons.GripOf(_world, c, main) == ForkSunder.Grip.Light || OpenWinter.Game.Rules.ForkRelicEffects.LightInGrapple(_world, c, main)) && !r.Stats(main).Ranged)) return main;
        // A race's or a script's natural weapon, which holds no slot, is one too.
        return natural.FirstOrDefault() ?? (main == null && NaturalWeapons.Items(_world, c) is [var own, ..] ? own.Item : null);
    }

    /// <summary>An attack on someone it grapples: with a light weapon, a natural one or a bare hand, at -4.</summary>
    void GrappleStrike(Creature c, Creature foe, Item? weapon, int penalty, float swing)
    {
        var a = Rules.Context(c, foe, weapon, false, Dice);
        a.Penalty = penalty + (GraspsLight(c, weapon) ? 0 : 4);
        if (NaturalWeapons.Is(weapon) && NaturalWeapons.Items(_world, c).Any(n => n.Item == weapon && n.Secondary)) a.Penalty += NaturalWeapons.SecondaryOf(c);
        Resolve(a, swing);
    }

    /// <summary>
    /// Creature local int: the damage it deals in a grapple (PHB p.156). 1: lethal, at -4 unless it may deal that freely; -1:
    /// nonlethal even when it may deal lethal damage freely. Unset: lethal for monks, those with Improved Unarmed Strike and
    /// creatures using a natural weapon or holding with a grab, nonlethal for everyone else.
    /// </summary>
    public const string GrappleLethalLocal = "OW_GRAPPLE_LETHAL";

    /// <summary>
    /// An opposed check to hurt: a bare hand's damage (or that of the attack that grabbed, and constriction). A bare hand's
    /// is nonlethal; the lethal kind costs -4 on the check to all but monks, those with Improved Unarmed Strike and creatures
    /// using a natural weapon (PHB p.156). <see cref="GrappleLethalLocal"/> chooses.
    /// </summary>
    void GrappleDamage(Creature c, Grappler g, Creature foe, int penalty)
    {
        if (SnatchHolds(c, g, foe)) { SnatchHurt(c, g, foe); return; }   // request 515: a snatching hold hurts with no check
        if (c.Locals.Floats.TryGetValue(NoGrappleHurtLocal, out float calm) && _world.Time < calm) { TellBoth(c, foe, "Grapple: no check to hurt the round it began with a weapon."); return; }
        bool free = g.Grab != null || CreatureRules.ClassLevel(c, NwRules.ClassMonk) > 0 || HasFeat(c, CombatK.FeatImprovedUnarmedStrike)
            || Creature?.Weapons(c).CreatureWeapons.Any() == true || NaturalWeapons.Items(_world, c).Count > 0;
        int choice = c.Locals.Ints.GetValueOrDefault(GrappleLethalLocal);
        bool lethal = choice > 0 || choice == 0 && free;
        if (GrappleCheck(c, foe, penalty, lethal && !free ? -4 : 0, out int mine, out int theirs))
        {
            TellBoth(c, foe, $"Grapple: {GrappleHurt(c, foe, g, grabbing: false, nonlethal: !lethal)} {(lethal ? "" : "nonlethal ")}damage ({mine} vs. {theirs}).");
            ForkGolems.Garrote(_world, c, foe, mine - theirs);   // request 440
        }
        else TellBoth(c, foe, $"Grapple: no damage ({mine} vs. {theirs}).");
    }

    int GrappleHurt(Creature c, Creature foe, Grappler g, bool grabbing, bool nonlethal = false)
    {
        var weapon = g.Grab?.Weapon is { IsDestroyed: false } w ? w : Creature?.Weapons(c).CreatureWeapons.FirstOrDefault();
        var roll = grabbing ? new DamageRoll() : Rules.Damage(Rules.Context(c, foe, weapon, false, Dice), critical: false);
        // Spikes and constriction hurt for real even when the hand holds back (PHB p.156 'nonlethal' is the unarmed strike's).
        var hard = nonlethal ? new DamageRoll { Power = roll.Power } : roll;
        if (g.Grab is { ConstrictDice: > 0 } k)
        {
            int more = k.ConstrictStrHalves * CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr) / 2;
            for (int i = 0; i < k.ConstrictDice; i++) more += Dice.Roll(k.ConstrictDie);
            hard.ByType[DamageBludgeoning] = hard.ByType.GetValueOrDefault(DamageBludgeoning) + Math.Max(1, more);
        }
        if (!grabbing) GrappleSpikes(c, hard);
        int dealt = 0;
        if (nonlethal && roll.ByType.Count > 0 && !HitPoints.TakesNoDamage(foe))
        {
            CreatureRules.EnsureInit(_world, foe);
            int before = foe.CurrentHitPoints;
            foe.CurrentHitPoints = before + MercyCushion;
            HitPoints.Damage(_world, foe, c.Id, roll.ByType, roll.Power, combat: true, unresisted: roll.Unresisted);
            dealt = Math.Max(0, before + MercyCushion - foe.CurrentHitPoints);
            foe.CurrentHitPoints = before;
            Nonlethal.Add(_world, foe, dealt);
            _world.MarkChanged(foe);
            roll = hard;
        }
        if (roll.ByType.Count == 0) return dealt;
        dealt += HitPoints.Damage(_world, foe, c.Id, roll.ByType, roll.Power, combat: true, unresisted: roll.Unresisted);
        if (!grabbing && dealt > 0) ForkDissolve.Armour(_world, c, foe, held: true);     // request 514: an ooze's acid on the one it holds
        if (dealt > 0) GrappleEvent("OW_ON_GRAPPLE_DAMAGE", c, foe)?.Add("AMOUNT", dealt).Fire();   // request 706-4
        return dealt;
    }

    /// <summary>What the fork_grapplemod rows of the creature add to the damage it deals in a grapple (armor spikes: 1d6 piercing, 1d4 for a Small one).</summary>
    void GrappleSpikes(Creature c, DamageRoll roll)
    {
        var t = _world.Resources.TwoDA("fork_grapplemod");
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1), race = t.GetInt(i, "Race", -1);
            if (feat < 0 && race < 0 || feat >= 0 && !HasFeat(c, feat) || race >= 0 && c.Race != race) continue;
            string spec = c.Size < MediumSize && t.Get(i, "SmallDice") is { Length: > 0 } small ? small : t.Get(i, "Dice");
            var dice = spec.ToLowerInvariant().Split('d');
            if (dice.Length != 2 || !int.TryParse(dice[0], out int n) || !int.TryParse(dice[1], out int die)) continue;
            int type = t.GetInt(i, "DamageType", DamagePiercing);
            roll.ByType[type] = roll.ByType.GetValueOrDefault(type) + Dice.Roll(n, die);
        }
        // Spikes bolted to the armour do the same without a fork_grapplemod row (SRD "Armor Spikes"): 1d6 piercing, 1d4
        // for a Small wearer.
        if (OpenWinter.Game.Rules.ForkGear.WearingArmourSpikes(_world, c))
            roll.ByType[DamagePiercing] = roll.ByType.GetValueOrDefault(DamagePiercing) + Dice.Roll(1, c.Size < MediumSize ? 4 : 6);
    }

    void GrapplePin(Creature c, Grappler g, Creature foe, int penalty)
    {
        var held = _grapples[foe.Id];
        bool mine = held.PinnedBy == c.Id && _world.Time < held.PinUntil;
        // Held fast for most of a round yet, or by someone else: the attack hurts instead.
        if (mine && held.PinUntil - _world.Time > RoundSeconds / 2 || !mine && IsPinned(foe)) { GrappleDamage(c, g, foe, penalty); return; }
        if (!GrappleCheck(c, foe, penalty, 0, out int roll, out int theirs)) { TellBoth(c, foe, $"Grapple: no pin ({roll} vs. {theirs})."); return; }
        held.PinnedBy = c.Id;
        held.PinUntil = _world.Time + RoundSeconds + 0.5;
        // Pinned, it can hold nobody down itself.
        foreach (var other in _grapples.Values) if (other.PinnedBy == foe.Id) other.PinnedBy = GameObject.InvalidId;
        TellBoth(c, foe, $"Grapple: pinned ({roll} vs. {theirs}).");
        if (mine) EarthsEmbrace(c, foe);
        GrapplePinned?.Invoke(c, foe);
        GrappleEvent("OW_ON_GRAPPLE_PIN", c, foe)?.Fire();
    }

    void GrappleBreakPin(Creature c, Grappler g, Creature foe, int penalty)
    {
        var pinner = GrapplePartners(c).FirstOrDefault(p => _grapples.Any(x => x.Key != c.Id && x.Value.PinnedBy == p.Id && _world.Time < x.Value.PinUntil));
        if (pinner == null) { GrappleDamage(c, g, foe, penalty); return; }
        int mine = 0, theirs = 0;
        if (!ForkFreeMove.Has(_world, c) && !GrappleCheck(c, pinner, penalty, 0, out mine, out theirs)) { TellBoth(c, pinner, $"Grapple: the pin holds ({mine} vs. {theirs})."); return; }
        foreach (var other in _grapples.Values) if (other.PinnedBy == pinner.Id) other.PinnedBy = GameObject.InvalidId;
        TellBoth(c, pinner, $"Grapple: the pin is broken ({mine} vs. {theirs}).");
    }

    /// <summary>A standard action: a check that beats everyone else's moves the whole grapple at half speed (+4 to move one pinned opponent).</summary>
    void GrappleMove(Creature c, Grappler g, int penalty)
    {
        if (g.MoveTo is not { } to) { ForkManeuvers.Tell(_world, c, "Grapple: choose a spot to move to."); return; }
        var others = GrapplePartners(c).ToList();
        int bonus = others.Count == 1 && PinnedBy(others[0]) == c ? 4 : 0;
        if (!BeatsAll(c, GrappleBonus(c, foe: Largest(others)) + ForkOnceBonus.TakeNext(_world, c, "GRAPPLE", Largest(others)) - penalty + bonus, others, out int mine, out int theirs))
        {
            ForkManeuvers.Tell(_world, c, $"Grapple: you can't move the grapple ({mine} vs. {theirs}).");
            return;
        }
        // Everyone in it goes along, also those holding on to the ones it grapples.
        var all = new List<Creature>(others);
        foreach (var o in others) foreach (var p in GrapplePartners(o)) if (p != c && !all.Contains(p) && !ForceHolds(p, o)) all.Add(p);
        foreach (var o in all)
            if (!MayBeMoved(o, c, bonus: bonus - penalty)) return;
        bool moved = _world.System<GrappleSystem>().MoveTogether(c, all, to);
        ForkManeuvers.Tell(_world, c, moved ? "You drag your opponent along." : "You can't drag your opponent there.");
        if (moved && Vector2.Distance(new(c.Position.X, c.Position.Y), new(to.X, to.Y)) < 0.1f) g.MoveTo = null;
    }

    /// <summary>One roll against a roll of each of the others; a tie goes to the higher modifier, and to the others when those are the same.</summary>
    bool BeatsAll(Creature c, int modifier, List<Creature> others, out int mine, out int best)
    {
        modifier += KeptAtOnce(c);
        mine = Dice.Roll(20) + modifier;
        best = int.MinValue;
        var rolls = new List<(Creature Who, int Modifier, int Total)>();
        foreach (var o in others)
        {
            int their = Against(o, c) + KeptAtOnce(o);
            rolls.Add((o, their, Dice.Roll(20) + their));
            best = Math.Max(best, rolls[^1].Total);
        }
        bool Wins(int total) => rolls.All(r => total > r.Total || total == r.Total && modifier > r.Modifier);
        bool won = Wins(mine);
        // 774-1: a kept reroll, then a kept bonus, of the one moving or breaking free
        if (!won && OpenWinter.Game.Rules.ForkOnceEffect.TakeReroll(_world, c, OpenWinter.Game.Rules.ForkOnceBonus.Attack)) won = Wins(mine = Dice.Roll(20) + modifier);
        if (!won && OpenWinter.Game.Rules.ForkOnceEffect.TakeBonus(_world, c, OpenWinter.Game.Rules.ForkOnceBonus.Attack, best - mine + 1) is > 0 and var more) won = Wins(mine += more);
        return won;
    }

    void GrappleDraw(Creature c, Grappler g, Creature foe, int penalty, float swing = 1f)
    {
        var weapon = _world.Inventory.AllItems(c).FirstOrDefault(i => !i.IsDestroyed && !c.Equipment.Values.Contains(i) && ForkWeapons.IsMelee(_world, i)
            && ForkWeapons.GripOf(_world, c, i) == ForkSunder.Grip.Light);
        if (weapon == null) { ForkManeuvers.Tell(_world, c, "You carry no light weapon to draw."); g.Choice = GrappleOption.Auto; return; }
        // Request 575 (PHB p.156): drawing is a move action, so it spends the round's move action and the attack goes on with the weapon; without a move action left there is no drawing.
        if (TurnEconomy.Used(c, TurnEconomy.Move)) { ForkManeuvers.Tell(_world, c, "You have no move action left to draw a weapon."); GrappleDamage(c, g, foe, penalty); return; }
        TurnEconomy.Note(_world, c, TurnEconomy.Move);
        if (!GrappleCheck(c, foe, penalty, 0, out int mine, out int theirs)) { ForkManeuvers.Tell(_world, c, $"Grapple: you can't get at your weapon ({mine} vs. {theirs})."); return; }
        bool drawn = _world.Inventory.Equip(c, weapon, EquipSlot.RightHand);
        if (drawn) g.Choice = GrappleOption.Attack;
        ForkManeuvers.Tell(_world, c, $"Grapple: weapon drawn ({mine} vs. {theirs}).");
        if (drawn) GrappleStrike(c, foe, weapon, penalty, swing);
    }

    /// <summary>
    /// Struggles free: a grapple check in place of an attack, or Escape Artist as a standard action if that is better
    /// (<paramref name="skill"/> gives its modifier; else the creature's own rank), against everyone grappling it, each of
    /// whom it has to beat. Pinned, winning only ends the pin.
    /// </summary>
    public bool GrappleEscape(Creature c, int penalty, bool standard, out bool usedSkill, int skill = int.MinValue)
    {
        usedSkill = false;
        if (!_grapples.TryGetValue(c.Id, out var g) || g.Partners.Count == 0) return false;
        int check = GrappleBonus(c, escaping: true, foe: PinnedBy(c) ?? Largest(GrapplePartners(c))) + ForkOnceBonus.TakeNext(_world, c, "GRAPPLE", PinnedBy(c) ?? Largest(GrapplePartners(c))) - penalty;
        if (standard && skill == int.MinValue)
        {
            var skills = _world.System<Skills.SkillSystem>();
            if (skills.Added("EscapeArtist") is var row and >= 0 && skills.Rank(c, row) is var rank and >= 0) skill = rank;
        }
        if (standard && skill > check) { check = skill; usedSkill = true; }
        int mine = 0, theirs = 0;
        bool free = ForkFreeMove.Has(_world, c);   // 563-15: freedom of movement escapes a grapple or a pin by itself
        if (PinnedBy(c) is { } pinner)
        {
            if (!free && !WinsOpposed(check, Against(pinner, c), out mine, out theirs, c, pinner, OpenWinter.Game.Rules.ForkOnceBonus.Attack)) { TellBoth(c, pinner, $"Grapple: still pinned ({mine} vs. {theirs})."); return false; }
            g.PinnedBy = GameObject.InvalidId;
            TellBoth(c, pinner, $"Grapple: the pin is broken ({mine} vs. {theirs}).");
            GrappleEscaped?.Invoke(pinner, c, true);
            GrappleEvent("OW_ON_GRAPPLE_ESCAPE", pinner, c)?.Add("PIN_ONLY", true).Fire();
            return true;
        }
        var others = GrapplePartners(c).ToList();
        bool won = free || (others.Count == 1 ? WinsOpposed(check, Against(others[0], c), out mine, out theirs, c, others[0], OpenWinter.Game.Rules.ForkOnceBonus.Attack) : BeatsAll(c, check, others, out mine, out theirs));
        foreach (var o in others) ForkManeuvers.Tell(_world, o, won ? "Your opponent breaks free of your grapple." : $"Your opponent fails to break free ({mine} vs. {theirs}).");
        ForkManeuvers.Tell(_world, c, won ? $"You break free of the grapple ({mine} vs. {theirs})." : $"You fail to break free ({mine} vs. {theirs}).");
        if (won)
        {
            foreach (var o in others)
            {
                GrappleEscaped?.Invoke(o, c, false);
                GrappleEvent("OW_ON_GRAPPLE_ESCAPE", o, c)?.Add("PIN_ONLY", false).Fire();
            }
            EndGrapple(c, "escape");
        }
        return won;
    }

    static bool Lost(out int mine, out int theirs) { mine = 0; theirs = 99; return false; }

    // ------------------------------------------------------------------ the clock

    /// <summary>
    /// Ends grapples that can't go on (dead, gone, apart; a helpless creature lets go of those it grabbed) and pins that
    /// ran out, and gives everyone in one that made no attack for a round its one choice.
    /// </summary>
    public void GrappleStep()
    {
        CrushStep();
        if (_grapples.Count == 0) return;
        foreach (var (id, g) in _grapples.ToList())
        {
            if (!_grapples.ContainsKey(id)) continue;
            if (_world.Get(id) is not Creature c || c.IsDestroyed || HitPoints.IsDead(c) || c.Area == null || !GrappleReplaced && g.ForceBy == GameObject.InvalidId)
            {
                foreach (uint other in g.Partners.Keys.ToList()) Unlink(id, other, "dead");
                _grapples.Remove(id);
                if (_world.Get(id) is Creature gone && gone.Locals.Ints.Remove(GrappleSystem.PrcMarkLocal)) gone.Locals.Ints.Remove(GrappleSystem.PrcLocal);
                continue;
            }
            if (g.PinnedBy != GameObject.InvalidId && _world.Time >= g.PinUntil) g.PinnedBy = GameObject.InvalidId;
            if (g.ForceBy != GameObject.InvalidId) RememberForcePin(c, g);
            bool helpless = CombatVision.Helpless(c);
            foreach (var (other, started) in g.Partners.ToList())
            {
                bool afar = other == g.ForceBy;   // a field of force holds at any distance
                if (_world.Get(other) is not Creature o || o.IsDestroyed || HitPoints.IsDead(o) || !afar && o.Area != c.Area) { Unlink(id, other, "dead"); continue; }
                if (started && helpless) { Unlink(id, other, "release"); continue; }
                if (afar || _grapples.GetValueOrDefault(other)?.ForceBy == id) continue;
                float reach = g.FarId == other ? g.Far : _grapples.GetValueOrDefault(other) is { } far && far.FarId == id ? far.Far : GrappleReach;
                if (Vector3.Distance(c.Position, o.Position) <= reach) continue;
                // One that holds with a limb only walks where it likes and takes along what it holds.
                if (started && g.Grab?.HoldOnly == true && MayBeMoved(o, c) && _world.System<GrappleSystem>().Bring(o, c.Position)) continue;
                Unlink(id, other, "apart");
            }
            if (!_grapples.ContainsKey(id) || g.Partners.Count == 0 || _world.Time - g.LastAct < RoundSeconds || !CanAttack(c)) continue;
            GrappleTurn(c, g, 0, 1f, first: true);
        }
    }
}
